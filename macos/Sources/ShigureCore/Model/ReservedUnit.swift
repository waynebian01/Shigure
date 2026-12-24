import Foundation

/// 单位身份编号体系（对齐 Shigure-Forever 1.2.4.1 / keymap UnitMappingVersion = 4）：
/// - `0`: 无目标
/// - `1..40`: 团队槽位（小队中 1=自己, 2..5=party1..4）
/// - `41`: 玩家，`42`: 目标，`43`: 焦点，`44`: 地面，`45`: 鼠标
/// - `46..50`: 首领 1..5
/// - `51..55`: 竞技场 1..5
/// - `56`: 其他单位（仅状态读取）
public enum ReservedUnit {
    public static let none = 0
    public static let maxTeamSlot = 40
    public static let player = 41
    public static let target = 42
    public static let focus = 43
    public static let cursor = 44
    public static let mouseover = 45
    public static let boss1 = 46
    public static let boss2 = 47
    public static let boss3 = 48
    public static let boss4 = 49
    public static let boss5 = 50
    public static let arena1 = 51
    public static let arena2 = 52
    public static let arena3 = 53
    public static let arena4 = 54
    public static let arena5 = 55
    public static let other = 56

    public static func displayText(_ unit: Int) -> String {
        switch unit {
        case none: return "无目标"
        case player: return "玩家"
        case target: return "目标"
        case focus: return "焦点"
        case cursor: return "地面"
        case mouseover: return "鼠标"
        case boss1...boss5: return "首领\(unit - boss1 + 1)"
        case arena1...arena5: return "竞技场\(unit - arena1 + 1)"
        case other: return "其他"
        default: return String(unit)
        }
    }

    public static func parseDisplayText(_ text: String?) -> Int? {
        let value = text?.trimmed() ?? ""
        switch value {
        case "无目标": return none
        case "玩家": return player
        case "目标": return target
        case "焦点": return focus
        case "地面": return cursor
        case "鼠标": return mouseover
        case "首领1": return boss1
        case "首领2": return boss2
        case "首领3": return boss3
        case "首领4": return boss4
        case "首领5": return boss5
        case "竞技场1": return arena1
        case "竞技场2": return arena2
        case "竞技场3": return arena3
        case "竞技场4": return arena4
        case "竞技场5": return arena5
        case "其他": return other
        default: return InvariantNumber.parseInt(value)
        }
    }

    /// 供 keymap 兼容旧文件（UnitMappingVersion < 4）升级保留单位号。
    public static func upgradeLegacyKeymapUnit(_ unit: Int, version: Int) -> Int {
        guard version < 4 else { return unit }
        switch unit {
        case 31: return player
        case 32: return target
        case 33: return focus
        case 34: return cursor
        case 35: return mouseover
        default: return unit
        }
    }
}

/// 宏条件在 keymap、模块和界面中统一使用原始标识。
public enum MacroConditionText {
    private static let legacyChannelingUnit = 36
    private static let legacyNoChannelingUnit = 37
    public static let channeling = "channeling"
    public static let noChanneling = "nochanneling"

    /// 兼容旧版 keymap 中误把引导条件写入 unit=36/37 的条目。
    public static func normalizeLegacyUnit(_ unit: Int, _ condition: String?) -> (unit: Int, condition: String) {
        let normalized = normalize(condition)
        switch unit {
        case legacyChannelingUnit:
            return (ReservedUnit.none, normalized.isEmpty ? channeling : normalized)
        case legacyNoChannelingUnit:
            return (ReservedUnit.none, normalized.isEmpty ? noChanneling : normalized)
        default:
            return (unit, normalized)
        }
    }

    public static func normalize(_ text: String?) -> String {
        let parts = (text ?? "")
            .split(separator: ",", omittingEmptySubsequences: true)
            .map { $0.trimmingCharacters(in: .whitespacesAndNewlines) }
            .filter { !$0.isEmpty }
            .map { part -> String in
                switch part.lowercased() {
                case "channeling", "引导中": return channeling
                case "nochanneling", "非引导": return noChanneling
                default: return part
                }
            }
        return parts.joined(separator: ", ")
    }

    public static func displayText(_ text: String?) -> String { normalize(text) }
}
