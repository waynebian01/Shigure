import Foundation

/// 公式与内联 `$calc[...]` 数值求值：
/// 支持 `+ - * /`、括号、一元正负、`$field[字段名]`、`int/round/floor/ceil/min/max` 及顶层比较运算符。
public enum FormulaEvaluator {
    public struct FormulaError: Error, CustomStringConvertible, Sendable {
        public let message: String
        public var description: String { message }
        public init(message: String) { self.message = message }
    }

    public static func evaluateDouble(
        _ expression: String?,
        state: GameState,
        fieldResolver: ((String) -> StateValue?)? = nil
    ) -> Result<Double, FormulaError> {
        let normalized = normalizeExpression(expression)
        if normalized.isBlank { return .failure(FormulaError(message: "公式为空。")) }
        do {
            var parser = Parser(text: Array(normalized), state: state, fieldResolver: fieldResolver)
            let result = try parser.parse()
            if result.isNaN || result.isInfinite { return .failure(FormulaError(message: "公式结果不是有效数字。")) }
            return .success(result)
        } catch let error as FormulaError {
            return .failure(error)
        } catch {
            return .failure(FormulaError(message: "\(error)"))
        }
    }

    public static func evaluateInt(
        _ expression: String?,
        state: GameState,
        fieldResolver: ((String) -> StateValue?)? = nil
    ) -> Result<Int, FormulaError> {
        switch evaluateDouble(expression, state: state, fieldResolver: fieldResolver) {
        case .failure(let err):
            return .failure(err)
        case .success(let result):
            guard abs(result) < 9.2e18 else { return .failure(FormulaError(message: "公式结果不是有效数字。")) }
            return .success(Int(result.rounded(.towardZero)))
        }
    }

    /// 提取公式中引用的所有字段名（用于 DAG 依赖排序与环检测）。
    public static func referencedFields(_ expression: String?) -> [String] {
        let normalized = normalizeExpression(expression)
        if normalized.isBlank { return [] }
        var collector = FieldCollector(text: Array(normalized))
        return collector.collect()
    }

    /// 判断公式是否为布尔表达式（包含顶层比较运算符）。
    public static func isBooleanExpression(_ expression: String?) -> Bool {
        let normalized = normalizeExpression(expression)
        if normalized.isBlank { return false }
        var depth = 0
        let chars = Array(normalized)
        var i = 0
        while i < chars.count {
            let c = chars[i]
            if c == "(" || c == "[" { depth += 1 }
            else if (c == ")" || c == "]") && depth > 0 { depth -= 1 }
            else if depth == 0 {
                if i + 1 < chars.count {
                    let next = chars[i + 1]
                    if (c == "=" && next == "=") || (c == "!" && next == "=")
                        || (c == ">" && next == "=") || (c == "<" && next == "=") {
                        return true
                    }
                }
                if c == ">" || c == "<" { return true }
            }
            i += 1
        }
        return false
    }

    /// 查找顶层单个赋值 `=`（排除 `==`、`!=`、`>=`、`<=` 以及括号内的 `=`）。
    private static func findAssignmentIndex(in text: String) -> String.Index? {
        var depth = 0
        var idx = text.startIndex
        while idx < text.endIndex {
            let c = text[idx]
            if c == "(" || c == "[" { depth += 1 }
            else if (c == ")" || c == "]") && depth > 0 { depth -= 1 }
            else if c == "=" && depth == 0 {
                let prev = idx > text.startIndex ? text[text.index(before: idx)] : nil
                let nextIdx = text.index(after: idx)
                let next = nextIdx < text.endIndex ? text[nextIdx] : nil
                if prev != "=" && prev != "!" && prev != ">" && prev != "<" && next != "=" {
                    return idx
                }
            }
            idx = text.index(after: idx)
        }
        return nil
    }

    /// 去掉 `#` 注释；若含 `名称 = 表达式`，只保留表达式。
    public static func normalizeExpression(_ expression: String?) -> String {
        let text = stripComment(expression).trimmed()
        if let eq = findAssignmentIndex(in: text), eq > text.startIndex, text.index(after: eq) < text.endIndex {
            return String(text[text.index(after: eq)...]).trimmed()
        }
        return text
    }

    public static func splitAssignment(_ expression: String?) -> (field: String, formula: String)? {
        let text = stripComment(expression).trimmed()
        guard let eq = findAssignmentIndex(in: text), eq > text.startIndex, text.index(after: eq) < text.endIndex else { return nil }
        let field = String(text[..<eq]).trimmed()
        let formula = String(text[text.index(after: eq)...]).trimmed()
        guard !field.isEmpty, !formula.isEmpty else { return nil }
        return (field, formula)
    }

    static func stripComment(_ expression: String?) -> String {
        let text = expression ?? ""
        guard let hash = text.firstIndex(of: "#") else { return text }
        return String(text[..<hash])
    }

    private static let functions: Set<String> = ["int", "round", "floor", "ceil", "min", "max"]

    private static func isIdentifierChar(_ c: Character) -> Bool {
        if c.isWhitespace { return false }
        return !"+-*/(),=!<>#[]".contains(c)
    }

    private struct FieldCollector {
        let text: [Character]
        var position = 0

        mutating func collect() -> [String] {
            var result: [String] = []
            while position < text.count {
                let c = text[position]
                if c == "$" && matchesPrefix("$field[") {
                    position += 7
                    let start = position
                    while position < text.count && text[position] != "]" { position += 1 }
                    let name = String(text[start..<position]).trimmed()
                    if !name.isEmpty { result.append(name) }
                    if position < text.count && text[position] == "]" { position += 1 }
                    continue
                }
                if c.isNumber || (c == "." && position + 1 < text.count && text[position + 1].isNumber) {
                    while position < text.count && (text[position].isNumber || text[position] == ".") { position += 1 }
                    continue
                }
                if FormulaEvaluator.isIdentifierChar(c) {
                    let start = position
                    while position < text.count && FormulaEvaluator.isIdentifierChar(text[position]) { position += 1 }
                    let ident = String(text[start..<position]).trimmed()
                    var look = position
                    while look < text.count && text[look].isWhitespace { look += 1 }
                    let isFuncCall = look < text.count && text[look] == "(" && FormulaEvaluator.functions.contains(ident.lowercased())
                    if !ident.isEmpty && !isFuncCall && InvariantNumber.parseDouble(ident) == nil {
                        result.append(ident)
                    }
                    continue
                }
                position += 1
            }
            return result
        }

        private func matchesPrefix(_ prefix: String) -> Bool {
            let chars = Array(prefix)
            guard position + chars.count <= text.count else { return false }
            for i in 0..<chars.count where text[position + i] != chars[i] { return false }
            return true
        }
    }

    private struct Parser {
        let text: [Character]
        let state: GameState
        let fieldResolver: ((String) -> StateValue?)?
        var position = 0

        init(text: [Character], state: GameState, fieldResolver: ((String) -> StateValue?)?) {
            self.text = text
            self.state = state
            self.fieldResolver = fieldResolver
        }

        var isEnd: Bool { position >= text.count }
        var current: Character { isEnd ? "\0" : text[position] }

        mutating func parse() throws -> Double {
            let value = try parseComparison()
            skipWhitespace()
            if !isEnd { throw error("无法识别\"\(current)\"。") }
            return value
        }

        mutating func parseComparison() throws -> Double {
            let left = try parseAdditive()
            skipWhitespace()
            if matchString("==") { return left == (try parseAdditive()) ? 1.0 : 0.0 }
            if matchString("!=") { return left != (try parseAdditive()) ? 1.0 : 0.0 }
            if matchString(">=") { return left >= (try parseAdditive()) ? 1.0 : 0.0 }
            if matchString("<=") { return left <= (try parseAdditive()) ? 1.0 : 0.0 }
            if match(">") { return left > (try parseAdditive()) ? 1.0 : 0.0 }
            if match("<") { return left < (try parseAdditive()) ? 1.0 : 0.0 }
            return left
        }

        mutating func parseAdditive() throws -> Double {
            var left = try parseTerm()
            while true {
                skipWhitespace()
                if match("+") { left += try parseTerm() }
                else if match("-") { left -= try parseTerm() }
                else { return left }
            }
        }

        mutating func parseTerm() throws -> Double {
            var left = try parseFactor()
            while true {
                skipWhitespace()
                if match("*") { left *= try parseFactor() }
                else if match("/") {
                    let right = try parseFactor()
                    if abs(right) < Double.ulpOfOne { throw error("除数不能为 0。") }
                    left /= right
                } else { return left }
            }
        }

        mutating func parseFactor() throws -> Double {
            skipWhitespace()
            if match("+") { return try parseFactor() }
            if match("-") { return -(try parseFactor()) }
            return try parsePrimary()
        }

        mutating func parsePrimary() throws -> Double {
            skipWhitespace()
            if isEnd { throw error("公式缺少操作数。") }
            if match("(") {
                let v = try parseComparison()
                skipWhitespace()
                if !match(")") { throw error("缺少右括号。") }
                return v
            }
            if matchString("$field[") {
                let start = position
                while !isEnd && current != "]" { position += 1 }
                guard !isEnd, current == "]" else { throw error("$field[...] 缺少右中括号。") }
                let fieldName = String(text[start..<position]).trimmed()
                position += 1
                return try resolveFieldNumeric(fieldName)
            }
            if current.isNumber || (current == "." && position + 1 < text.count && text[position + 1].isNumber) {
                return try parseNumber()
            }
            let ident = readIdentifier()
            if ident.isEmpty { throw error("无法识别\"\(current)\"。") }
            skipWhitespace()
            if match("(") {
                return try parseFunction(ident)
            }
            return try resolveFieldNumeric(ident)
        }

        mutating func parseFunction(_ name: String) throws -> Double {
            var args: [Double] = []
            skipWhitespace()
            if !match(")") {
                while true {
                    args.append(try parseComparison())
                    skipWhitespace()
                    if match(",") { continue }
                    if match(")") { break }
                    throw error("函数 \(name) 缺少右括号或逗号。")
                }
            }
            switch name.lowercased() {
            case "int":
                guard args.count == 1 else { throw error("int 需要 1 个参数。") }
                return args[0].rounded(.towardZero)
            case "round":
                guard args.count == 1 else { throw error("round 需要 1 个参数。") }
                return args[0].rounded(.toNearestOrEven)
            case "floor":
                guard args.count == 1 else { throw error("floor 需要 1 个参数。") }
                return floor(args[0])
            case "ceil":
                guard args.count == 1 else { throw error("ceil 需要 1 个参数。") }
                return ceil(args[0])
            case "min":
                guard !args.isEmpty else { throw error("min 至少需要 1 个参数。") }
                return args.min()!
            case "max":
                guard !args.isEmpty else { throw error("max 至少需要 1 个参数。") }
                return args.max()!
            default:
                throw error("不支持的函数：\(name)。")
            }
        }

        mutating func parseNumber() throws -> Double {
            let start = position
            var dotSeen = false
            while !isEnd {
                if current.isNumber { position += 1 }
                else if current == "." && !dotSeen { dotSeen = true; position += 1 }
                else { break }
            }
            let token = String(text[start..<position])
            guard let v = InvariantNumber.parseDouble(token) else { throw error("无效数字：\(token)。") }
            return v
        }

        mutating func readIdentifier() -> String {
            let start = position
            while !isEnd && FormulaEvaluator.isIdentifierChar(current) { position += 1 }
            return String(text[start..<position]).trimmed()
        }

        func resolveFieldNumeric(_ name: String) throws -> Double {
            let value: StateValue?
            if let fieldResolver {
                value = fieldResolver(name)
            } else {
                value = ModuleConditionEvaluator.resolveFieldValue(name, in: state)
            }
            guard let value else { return 0 }
            guard let num = value.doubleValue else { throw error("字段“\(name)”不是数字。") }
            return num
        }

        mutating func skipWhitespace() {
            while !isEnd && current.isWhitespace { position += 1 }
        }

        mutating func match(_ expected: Character) -> Bool {
            guard !isEnd && current == expected else { return false }
            position += 1
            return true
        }

        mutating func matchString(_ expected: String) -> Bool {
            let chars = Array(expected)
            guard position + chars.count <= text.count else { return false }
            for i in 0..<chars.count where text[position + i] != chars[i] { return false }
            position += chars.count
            return true
        }

        func error(_ message: String) -> FormulaError { FormulaError(message: message) }
    }
}
