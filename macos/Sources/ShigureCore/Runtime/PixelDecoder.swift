import Foundation

/// BGRA 像素缓冲（物理像素）。
public struct PixelBuffer: Sendable {
    public let width: Int
    public let height: Int
    public let bytesPerRow: Int
    public let bgra: [UInt8]

    public init(width: Int, height: Int, bytesPerRow: Int, bgra: [UInt8]) {
        self.width = width
        self.height = height
        self.bytesPerRow = bytesPerRow
        self.bgra = bgra
    }

    @inline(__always)
    public func rgb(x: Int, y: Int) -> (r: UInt8, g: UInt8, b: UInt8) {
        let offset = y * bytesPerRow + x * 4
        return (bgra[offset + 2], bgra[offset + 1], bgra[offset])
    }

    @inline(__always)
    public func rgb24(x: Int, y: Int) -> Int {
        let offset = y * bytesPerRow + x * 4
        return (Int(bgra[offset + 2]) << 16) | (Int(bgra[offset + 1]) << 8) | Int(bgra[offset])
    }

    /// 测试辅助：由 RGB 三元组网格构造。
    public static func make(rows: [[(UInt8, UInt8, UInt8)]]) -> PixelBuffer {
        let height = rows.count
        let width = rows.first?.count ?? 0
        var bytes = [UInt8](repeating: 0, count: width * height * 4)
        for (y, row) in rows.enumerated() {
            for (x, px) in row.enumerated() {
                let o = (y * width + x) * 4
                bytes[o] = px.2
                bytes[o + 1] = px.1
                bytes[o + 2] = px.0
                bytes[o + 3] = 255
            }
        }
        return PixelBuffer(width: width, height: height, bytesPerRow: width * 4, bgra: bytes)
    }
}

/// Yonaguni 双行 1530 格 + RGB24 像素协议解码器（纯函数，与截屏实现解耦，兼容旧 CountBars/治疗吸收网格）。
public enum PixelDecoder {
    public static let topRowBlockCount = MainPixelLayout.maxCapacity
    public static let topRowFirstSchemeMax = MainPixelLayout.schemeSpan
    public static let topRowStartSearchWidth = 510
    public static let healAbsorbMaxRows = 6
    public static let healAbsorbMaxUnits = 30

    private enum IndexedRowKind {
        case main
        case nameplate
        case group
    }

    private struct MainRowAnchor {
        let anchorX: Int
        let anchorY: Int
        let lastBarY: Int
        let rowData: [Int: Int]
    }

    private struct IndexedRowDecodeResult {
        let rowData: [Int: Int]
        let sawEndMarker: Bool
        let calibrated: Bool
    }

    public struct Decoded: Sendable, Equatable {
        public var rowData: [Int: Int]
        public var barData: [Int: Int]
        public var healAbsorbData: [Int: Int]
        public var nameplateRowData: [Int: Int]
        public var groupRowData: [Int: Int]
        public var groupHealthData: [Int: GroupMemberHealthRaw]
        public var anchorRow: Int?
        public var nameplateRow: Int?
        public var groupRow: Int?
        public var markerRow: Int?
        public var failureReason: String?

        public init(
            rowData: [Int: Int] = [:],
            barData: [Int: Int] = [:],
            healAbsorbData: [Int: Int] = [:],
            nameplateRowData: [Int: Int] = [:],
            groupRowData: [Int: Int] = [:],
            groupHealthData: [Int: GroupMemberHealthRaw] = [:],
            anchorRow: Int? = nil,
            nameplateRow: Int? = nil,
            groupRow: Int? = nil,
            markerRow: Int? = nil,
            failureReason: String? = nil
        ) {
            self.rowData = rowData
            self.barData = barData
            self.healAbsorbData = healAbsorbData
            self.nameplateRowData = nameplateRowData
            self.groupRowData = groupRowData
            self.groupHealthData = groupHealthData
            self.anchorRow = anchorRow
            self.nameplateRow = nameplateRow
            self.groupRow = groupRow
            self.markerRow = markerRow
            self.failureReason = failureReason
        }
    }

    /// 完整解码：Row 0 主色条（1..1530 + RGB24）→ Row 1 合并队伍行 (0,2,161) / 独立队伍血量行 (0,2,160) / 旧 CountBars。
    public static func decode(_ buffer: PixelBuffer) -> Decoded {
        var result = Decoded()
        guard buffer.width > 0, buffer.height > 0 else {
            result.failureReason = "目标窗口客户区尺寸无效"
            return result
        }

        // 1. 优先沿 macOS 插件左上角向上延伸的引导竖线 (255,0,255) 自上而下直达主行起点；
        //    无引导线时回退为逐行扫描，并要求主行具备完整终止标记以避免误命中上方 3D 场景暗色像素。
        guard let mainAnchor = findMainRowViaTopGuide(buffer) ?? findMainRowByScanning(buffer) else {
            result.failureReason = "未找到有效的状态像素起始标记"
            return result
        }
        let anchorX = mainAnchor.anchorX
        let lastBarY = mainAnchor.lastBarY
        result.anchorRow = mainAnchor.anchorY
        result.rowData = mainAnchor.rowData

        // 2. 搜索主行下方的行标记：姓名板行 (0,2,162)、合并队伍行 (0,2,161)、旧独立血量行 (0,2,160)、旧 CountBars (1,0,0)。
        let searchStartY = lastBarY + 1
        var nameplateRowStart: Int?, nameplateRowEnd: Int?, nameplateRowClosed = false
        var groupRowStart: Int?, groupRowEnd: Int?, groupRowClosed = false
        var groupHealthStart: Int?, groupHealthEnd: Int?, groupHealthClosed = false
        var legacyBarY: Int?

        if searchStartY < buffer.height {
            for y in searchStartY..<buffer.height {
                let c = buffer.rgb(x: anchorX, y: y)
                let c0 = anchorX == 0 ? c : buffer.rgb(x: 0, y: y)
                if legacyBarY == nil && isRedMarker(c0) {
                    legacyBarY = y
                }
                if !nameplateRowClosed && (isNameplateRowStartMarker(c) || isNameplateRowStartMarker(c0)) {
                    if nameplateRowStart == nil { nameplateRowStart = y }
                    nameplateRowEnd = y
                } else if nameplateRowStart != nil {
                    nameplateRowClosed = true
                }
                if !groupRowClosed && (isGroupRowStartMarker(c) || isGroupRowStartMarker(c0)) {
                    if groupRowStart == nil { groupRowStart = y }
                    groupRowEnd = y
                } else if groupRowStart != nil {
                    groupRowClosed = true
                }
                if !groupHealthClosed && (isGroupHealthStartMarker(c) || isGroupHealthStartMarker(c0)) {
                    if groupHealthStart == nil { groupHealthStart = y }
                    groupHealthEnd = y
                } else if groupHealthStart != nil {
                    groupHealthClosed = true
                }
            }
        }

        if let s = nameplateRowStart, let e = nameplateRowEnd {
            let midY = (s + e) / 2
            result.nameplateRow = midY
            result.nameplateRowData = decodeNameplateRow(buffer, y: midY)
        }

        if let s = groupRowStart, let e = groupRowEnd {
            let midY = (s + e) / 2
            result.groupRow = midY
            let (gRow, gHealth) = decodeCombinedGroupRow(buffer, y: midY)
            result.groupRowData = gRow
            result.groupHealthData = gHealth
        } else if let s = groupHealthStart, let e = groupHealthEnd {
            let midY = (s + e) / 2
            result.groupRow = midY
            result.groupHealthData = decodeGroupHealthRow(buffer, y: midY)
        }

        if let markerY = legacyBarY {
            result.markerRow = markerY
            result.barData = scanLeftMarkerRow(buffer, y: markerY)
            result.healAbsorbData = scanHealAbsorbGrid(buffer, markerY: markerY)
        }

        return result
    }

    // MARK: - 主行锚点定位（引导竖线 + 逐行回退）

    private static func findMainRowViaTopGuide(_ buffer: PixelBuffer) -> MainRowAnchor? {
        let searchLimit = min(topRowStartSearchWidth, buffer.width)
        let xOffsets = [0, -1, 1, -2, 2]
        for y in 0..<buffer.height {
            for x in 0..<searchLimit {
                guard isTopGuideMarker(buffer.rgb(x: x, y: y)) else { continue }
                if y > 0 && isTopGuideMarker(buffer.rgb(x: x, y: y - 1)) { continue }

                var guideBottomY = y
                while guideBottomY + 1 < buffer.height && isTopGuideMarker(buffer.rgb(x: x, y: guideBottomY + 1)) {
                    guideBottomY += 1
                }

                // 在竖线底端紧邻的 1..4 像素行内定位主行 step==1（容忍缩放边界 1px 过渡缝）。
                let maxCandidateY = min(buffer.height - 1, guideBottomY + 4)
                guard guideBottomY + 1 <= maxCandidateY else { continue }
                for candidateY in (guideBottomY + 1)...maxCandidateY {
                    for dx in xOffsets {
                        let candidateX = x + dx
                        guard candidateX >= 0 && candidateX < buffer.width else { continue }
                        guard decodeTopRowBlock(buffer.rgb(x: candidateX, y: candidateY))?.step == 1 else { continue }
                        if let found = tryDecodeMainRow(buffer, anchorX: candidateX, anchorY: candidateY, preferredStartX: candidateX) {
                            return found
                        }
                    }
                }
            }
        }
        return nil
    }

    private static func findMainRowByScanning(_ buffer: PixelBuffer) -> MainRowAnchor? {
        let searchLimit = min(topRowStartSearchWidth, buffer.width)
        for y in 0..<buffer.height {
            var x = 0
            while x < searchLimit {
                if decodeTopRowBlock(buffer.rgb(x: x, y: y))?.step == 1 {
                    if let found = tryDecodeMainRow(buffer, anchorX: x, anchorY: y, preferredStartX: x) {
                        return found
                    }
                    while x + 1 < searchLimit && decodeTopRowBlock(buffer.rgb(x: x + 1, y: y))?.step == 1 {
                        x += 1
                    }
                }
                x += 1
            }
        }
        return nil
    }

    private static func tryDecodeMainRow(
        _ buffer: PixelBuffer,
        anchorX: Int,
        anchorY: Int,
        preferredStartX: Int?
    ) -> MainRowAnchor? {
        var lastBarY = anchorY
        while lastBarY + 1 < buffer.height,
              let decoded = decodeTopRowBlock(buffer.rgb(x: anchorX, y: lastBarY + 1)),
              decoded.step == 1 {
            lastBarY += 1
        }
        let mainSampleY = (anchorY + lastBarY) / 2
        if let rowData = decodeValidatedMainRow(buffer, y: mainSampleY, preferredStartX: preferredStartX) {
            return MainRowAnchor(anchorX: anchorX, anchorY: anchorY, lastBarY: lastBarY, rowData: rowData)
        }
        if mainSampleY != anchorY,
           let rowData = decodeValidatedMainRow(buffer, y: anchorY, preferredStartX: preferredStartX) {
            return MainRowAnchor(anchorX: anchorX, anchorY: anchorY, lastBarY: lastBarY, rowData: rowData)
        }
        return nil
    }

    private static func decodeValidatedMainRow(_ buffer: PixelBuffer, y: Int, preferredStartX: Int?) -> [Int: Int]? {
        let startMinX = (preferredStartX ?? 0) + 1
        guard hasTopRowEndMarker(buffer, y: y, fromX: startMinX) else { return nil }
        var ignored: [Int: GroupMemberHealthRaw]? = nil
        let decoded = decodeIndexedRowDetails(buffer, y: y, kind: .main, preferredStartX: preferredStartX, groupHealth: &ignored)
        guard decoded.sawEndMarker, !decoded.rowData.isEmpty else { return nil }
        guard decoded.calibrated || decoded.rowData.count >= 2 else { return nil }
        return decoded.rowData
    }

    private static func hasTopRowEndMarker(_ buffer: PixelBuffer, y: Int, fromX: Int) -> Bool {
        guard fromX < buffer.width else { return false }
        for x in fromX..<buffer.width {
            if isTopRowEndMarker(buffer.rgb(x: x, y: y)) { return true }
        }
        return false
    }

    // MARK: - 顶行与合并队伍行解码

    public static func scanTopRow(_ buffer: PixelBuffer, y: Int) -> [Int: Int] {
        var ignored: [Int: GroupMemberHealthRaw]? = nil
        return decodeIndexedRowDetails(buffer, y: y, kind: .main, preferredStartX: nil, groupHealth: &ignored).rowData
    }

    public static func decodeNameplateRow(_ buffer: PixelBuffer, y: Int) -> [Int: Int] {
        var ignored: [Int: GroupMemberHealthRaw]? = nil
        return decodeIndexedRowDetails(buffer, y: y, kind: .nameplate, preferredStartX: nil, groupHealth: &ignored).rowData
    }

    public static func decodeCombinedGroupRow(_ buffer: PixelBuffer, y: Int) -> ([Int: Int], [Int: GroupMemberHealthRaw]) {
        var health: [Int: GroupMemberHealthRaw]? = [:]
        let row = decodeIndexedRowDetails(buffer, y: y, kind: .group, preferredStartX: nil, groupHealth: &health).rowData
        return (row, health ?? [:])
    }

    private static func decodeIndexedRowDetails(
        _ buffer: PixelBuffer,
        y: Int,
        kind: IndexedRowKind,
        preferredStartX: Int?,
        groupHealth: inout [Int: GroupMemberHealthRaw]?
    ) -> IndexedRowDecodeResult {
        var rowData: [Int: Int] = [:]
        let prefixCells: Int
        switch kind {
        case .group: prefixCells = GroupStateLayout.rowPrefixCells
        case .nameplate: prefixCells = NameplateStateLayout.rowPrefixCells
        case .main: prefixCells = 0
        }
        let width = buffer.width
        let searchLimit = min(topRowStartSearchWidth, width)

        var startX = -1
        if let preferredStartX, preferredStartX >= 0, preferredStartX < width,
           matchesRowStart(buffer.rgb(x: preferredStartX, y: y), kind: kind) {
            startX = preferredStartX
        } else {
            for x in 0..<searchLimit {
                if matchesRowStart(buffer.rgb(x: x, y: y), kind: kind) {
                    startX = x
                    break
                }
            }
        }
        guard startX >= 0 else {
            return IndexedRowDecodeResult(rowData: rowData, sawEndMarker: false, calibrated: false)
        }

        var (rowWidth, calibratedCapacity) = findRowLayout(buffer, y: y, startX: startX, kind: kind, prefixCells: prefixCells)
        var scanStartX = startX
        if kind == .group {
            guard rowWidth > 0, calibratedCapacity > 0 else {
                return IndexedRowDecodeResult(rowData: rowData, sawEndMarker: false, calibrated: false)
            }
            let groupDivisor = calibratedCapacity + 1 + prefixCells
            var healthMap = groupHealth ?? [:]
            readGroupHealthCells(buffer, y: y, startX: startX, rowWidth: rowWidth, totalCells: groupDivisor, into: &healthMap)
            groupHealth = healthMap
            let firstIndexedNumerator = 2 * Int64(prefixCells) * Int64(rowWidth) - Int64(groupDivisor)
            scanStartX = max(startX + 1, startX + Int((firstIndexedNumerator + 2 * Int64(groupDivisor) - 1) / (2 * Int64(groupDivisor))))
        } else if kind == .nameplate {
            if rowWidth > 0 && calibratedCapacity > 0 {
                let divisor = calibratedCapacity + 1 + prefixCells
                let firstIndexedNumerator = 2 * Int64(prefixCells) * Int64(rowWidth) - Int64(divisor)
                scanStartX = max(startX + 1, startX + Int((firstIndexedNumerator + 2 * Int64(divisor) - 1) / (2 * Int64(divisor))))
            } else {
                while scanStartX < width && isNameplateRowStartMarker(buffer.rgb(x: scanStartX, y: y)) {
                    scanStartX += 1
                }
            }
        }

        // 记录同一 step 的连续像素值，取段中值以抗光环字形左右边缘露底色。
        var runStep = 0
        var runValues: [Int] = []
        var maxStep = 0
        var sawEndMarker = false

        func commitRun() {
            guard runStep >= 1, !runValues.isEmpty else { return }
            rowData[runStep] = runValues[runValues.count / 2]
            maxStep = max(maxStep, runStep)
            runStep = 0
            runValues.removeAll(keepingCapacity: true)
        }

        var x = scanStartX
        while x < width {
            let px = buffer.rgb(x: x, y: y)
            if isTopRowEndMarker(px) {
                sawEndMarker = true
                commitRun()
                break
            }

            if let rgbMarker = decodeRgbSpellMarker(px) {
                commitRun()
                if rowWidth == 0 || calibratedCapacity != rgbMarker.capacity {
                    rowWidth = findRowWidth(buffer, y: y, startX: startX, markerX: x,
                                            markerStep: rgbMarker.step, capacity: rgbMarker.capacity,
                                            kind: kind, prefixCells: prefixCells)
                    calibratedCapacity = rowWidth > 0 ? rgbMarker.capacity : 0
                }
                if rowWidth == 0 {
                    return IndexedRowDecodeResult(rowData: rowData, sawEndMarker: false, calibrated: false)
                }
                let divisor = rgbMarker.capacity + 1 + prefixCells
                let markerCell = Int(((2 * Int64(x - startX) + 1) * Int64(divisor)) / (2 * Int64(rowWidth)))
                if markerCell != rgbMarker.step - 1 + prefixCells {
                    x += 1
                    continue
                }
                let payloadCell = rgbMarker.step + prefixCells
                let payloadX = startX + Int(((2 * Int64(payloadCell) + 1) * Int64(rowWidth)) / (2 * Int64(divisor)))
                if payloadX >= 0 && payloadX < width {
                    rowData[rgbMarker.step] = buffer.rgb24(x: payloadX, y: y)
                }
                maxStep = max(maxStep, rgbMarker.step + 1)
                let nextCell = rgbMarker.step + 1 + prefixCells
                let nextNum = 2 * Int64(nextCell) * Int64(rowWidth) - Int64(divisor)
                let payloadEnd = startX + Int((nextNum + 2 * Int64(divisor) - 1) / (2 * Int64(divisor)))
                x = max(x + 1, payloadEnd)
                continue
            }

            if let decoded = decodeTopRowBlock(px) {
                let validStep: Bool
                if rowWidth > 0 && calibratedCapacity > 0 {
                    let divisor = calibratedCapacity + 1 + prefixCells
                    let expectedStep = 1 - prefixCells + Int(((2 * Int64(x - startX) + 1) * Int64(divisor)) / (2 * Int64(rowWidth)))
                    validStep = decoded.step == expectedStep
                } else {
                    validStep = decoded.step >= maxStep
                }
                if validStep {
                    if decoded.step != runStep {
                        commitRun()
                        runStep = decoded.step
                    }
                    runValues.append(decoded.value)
                    if decoded.step == topRowBlockCount {
                        // 等该段结束或行尾再提交
                    }
                } else {
                    commitRun()
                }
            } else {
                commitRun()
            }
            x += 1
        }
        commitRun()
        return IndexedRowDecodeResult(rowData: rowData, sawEndMarker: sawEndMarker, calibrated: rowWidth > 0 && calibratedCapacity > 0)
    }

    private static func findRowLayout(
        _ buffer: PixelBuffer,
        y: Int,
        startX: Int,
        kind: IndexedRowKind,
        prefixCells: Int
    ) -> (width: Int, capacity: Int) {
        let len = buffer.width
        var x = len - 1
        while x > startX {
            if !isTopRowEndMarker(buffer.rgb(x: x, y: y)) {
                x -= 1
                continue
            }
            let endX = x
            while x > startX && isTopRowEndMarker(buffer.rgb(x: x - 1, y: y)) {
                x -= 1
            }
            let candidateWidth = endX + 1 - startX
            for tier in MainPixelLayout.capacityTiers {
                let divisor = tier + 1 + prefixCells
                if candidateWidth < divisor { continue }
                let firstCenter = startX + Int(Int64(candidateWidth) / (2 * Int64(divisor)))
                let endCenter = startX + Int(Int64(2 * divisor - 1) * Int64(candidateWidth) / (2 * Int64(divisor)))
                guard firstCenter < len, endCenter < len, isTopRowEndMarker(buffer.rgb(x: endCenter, y: y)) else { continue }
                let firstColor = buffer.rgb(x: firstCenter, y: y)
                let firstMatches: Bool
                if kind == .main {
                    if let d = decodeTopRowBlock(firstColor), d.step == 1 {
                        firstMatches = true
                    } else if let m = decodeRgbSpellMarker(firstColor), m.step == 1 && m.capacity == tier {
                        firstMatches = true
                    } else {
                        firstMatches = false
                    }
                } else {
                    firstMatches = matchesRowStart(firstColor, kind: kind)
                }
                guard firstMatches else { continue }
                if matchesTierSampleCell(buffer, y: y, startX: startX, width: candidateWidth, tier: tier, prefixCells: prefixCells) {
                    return (candidateWidth, tier)
                }
            }
            x -= 1
        }
        return (0, 0)
    }

    private static func matchesTierSampleCell(
        _ buffer: PixelBuffer,
        y: Int,
        startX: Int,
        width: Int,
        tier: Int,
        prefixCells: Int
    ) -> Bool {
        let divisor = tier + 1 + prefixCells
        let minTailStep = max(prefixCells > 0 ? 1 : 2, tier - 64)
        for step in stride(from: tier, through: minTailStep, by: -1) {
            let status = checkTierStepCell(buffer, y: y, startX: startX, width: width, tier: tier, divisor: divisor, prefixCells: prefixCells, step: step)
            if status != 0 { return status > 0 }
        }
        let leadStart = prefixCells > 0 ? 1 : 2
        let leadEnd = min(tier, 64)
        var matched = 0
        if leadStart <= leadEnd {
            for step in leadStart...leadEnd {
                let status = checkTierStepCell(buffer, y: y, startX: startX, width: width, tier: tier, divisor: divisor, prefixCells: prefixCells, step: step)
                if status < 0 { return false }
                if status > 0 {
                    matched += 1
                    if matched >= 8 { return true }
                }
            }
        }
        return matched > 0
    }

    /// 返回 0=黑底继续，1=命中当前档位，-1=不匹配当前档位。
    private static func checkTierStepCell(
        _ buffer: PixelBuffer,
        y: Int,
        startX: Int,
        width: Int,
        tier: Int,
        divisor: Int,
        prefixCells: Int,
        step: Int
    ) -> Int {
        let cell = step - 1 + prefixCells
        let center = startX + Int(Int64(2 * cell + 1) * Int64(width) / (2 * Int64(divisor)))
        guard center >= 0 && center < buffer.width else { return -1 }
        if buffer.rgb24(x: center, y: y) == 0 { return 0 }
        let color = buffer.rgb(x: center, y: y)
        if let decoded = decodeTopRowBlock(color), decoded.step == step { return 1 }
        if step < tier, let rgb = decodeRgbSpellMarker(color), rgb.step == step && rgb.capacity == tier { return 1 }
        return -1
    }

    private static func findRowWidth(
        _ buffer: PixelBuffer,
        y: Int,
        startX: Int,
        markerX: Int,
        markerStep: Int,
        capacity: Int,
        kind: IndexedRowKind,
        prefixCells: Int
    ) -> Int {
        let divisor = capacity + 1 + prefixCells
        let len = buffer.width
        let markerRaw = buffer.rgb24(x: markerX, y: y)
        var x = markerX + 1
        while x < len {
            if !isTopRowEndMarker(buffer.rgb(x: x, y: y)) {
                x += 1
                continue
            }
            while x + 1 < len && isTopRowEndMarker(buffer.rgb(x: x + 1, y: y)) {
                x += 1
            }
            let width = x + 1 - startX
            if width < divisor { x += 1; continue }
            if prefixCells > 0 {
                let firstCenter = startX + Int(Int64(width) / (2 * Int64(divisor)))
                if firstCenter >= len || !matchesRowStart(buffer.rgb(x: firstCenter, y: y), kind: kind) {
                    x += 1; continue
                }
            }
            let markerCell = markerStep - 1 + prefixCells
            let markerCenter = startX + Int(Int64(2 * markerCell + 1) * Int64(width) / (2 * Int64(divisor)))
            if markerCenter < 0 || markerCenter >= len || buffer.rgb24(x: markerCenter, y: y) != markerRaw {
                x += 1; continue
            }
            let lastCell = capacity - 1 + prefixCells
            let lastCenter = startX + Int(Int64(2 * lastCell + 1) * Int64(width) / (2 * Int64(divisor)))
            if lastCenter < len, let last = decodeTopRowBlock(buffer.rgb(x: lastCenter, y: y)), last.step == capacity {
                return width
            }
            let lastMarkerCell = capacity - 2 + prefixCells
            let lastMarkerCenter = startX + Int(Int64(2 * lastMarkerCell + 1) * Int64(width) / (2 * Int64(divisor)))
            if lastMarkerCenter >= 0 && lastMarkerCenter < len,
               let lm = decodeRgbSpellMarker(buffer.rgb(x: lastMarkerCenter, y: y)),
               lm.step == capacity - 1 && lm.capacity == capacity {
                return width
            }
            if matchesTierSampleCell(buffer, y: y, startX: startX, width: width, tier: capacity, prefixCells: prefixCells) {
                return width
            }
            x += 1
        }
        return 0
    }

    // MARK: - 队伍生命 RGB24 格解码

    public static func decodeGroupHealthRow(_ buffer: PixelBuffer, y: Int) -> [Int: GroupMemberHealthRaw] {
        var result: [Int: GroupMemberHealthRaw] = [:]
        let searchLimit = min(topRowStartSearchWidth, buffer.width)
        var startX = -1
        for x in 0..<searchLimit where isGroupHealthStartMarker(buffer.rgb(x: x, y: y)) {
            startX = x
            break
        }
        guard startX >= 0 else { return result }
        let totalCells = GroupStateLayout.healthRowTotalCells
        var rowWidth = 0
        var x = buffer.width - 1
        while x > startX {
            if !isTopRowEndMarker(buffer.rgb(x: x, y: y)) { x -= 1; continue }
            let endX = x
            while x > startX && isTopRowEndMarker(buffer.rgb(x: x - 1, y: y)) { x -= 1 }
            let width = endX + 1 - startX
            if width >= totalCells {
                let startCenter = startX + Int(Int64(width) / (2 * Int64(totalCells)))
                let endCenter = startX + Int(Int64(2 * (totalCells - 1) + 1) * Int64(width) / (2 * Int64(totalCells)))
                if startCenter < buffer.width && endCenter < buffer.width
                    && isGroupHealthStartMarker(buffer.rgb(x: startCenter, y: y))
                    && isTopRowEndMarker(buffer.rgb(x: endCenter, y: y)) {
                    rowWidth = width
                    break
                }
            }
            x -= 1
        }
        guard rowWidth > 0 else { return result }
        readGroupHealthCells(buffer, y: y, startX: startX, rowWidth: rowWidth, totalCells: totalCells, into: &result)
        return result
    }

    private static func readGroupHealthCells(
        _ buffer: PixelBuffer,
        y: Int,
        startX: Int,
        rowWidth: Int,
        totalCells: Int,
        into target: inout [Int: GroupMemberHealthRaw]
    ) {
        @inline(__always)
        func readCell(_ cell: Int) -> Int {
            let cx = startX + Int(Int64(2 * cell + 1) * Int64(rowWidth) / (2 * Int64(totalCells)))
            return (cx >= 0 && cx < buffer.width) ? buffer.rgb24(x: cx, y: y) : 0
        }

        for slot in 1...GroupStateLayout.slotCount {
            let base = 1 + (slot - 1) * GroupStateLayout.healthRowFieldsPerSlot
            let hp = readCell(base)
            let hpMax = readCell(base + 1)
            let inc = readCell(base + 2)
            let absorb = readCell(base + 3)
            if hp != 0 || hpMax != 0 || inc != 0 || absorb != 0 {
                target[slot] = GroupMemberHealthRaw(health: hp, healthMax: hpMax, incomingHeals: inc, healAbsorbs: absorb)
            }
        }
    }

    // MARK: - 颜色判定与旧版协议兼容

    /// 普通数据格：R ∈ [0..5]，G ∈ [1..255]，step = R*255 + G ≤ 1530，value = B。
    @inline(__always)
    static func decodeTopRowBlock(_ px: (r: UInt8, g: UInt8, b: UInt8)) -> (step: Int, value: Int)? {
        guard px.g >= 1, Int(px.r) <= MainPixelLayout.maxScheme else { return nil }
        let step = Int(px.r) * MainPixelLayout.schemeSpan + Int(px.g)
        guard step >= 1, step <= topRowBlockCount else { return nil }
        return (step, Int(px.b))
    }

    /// 两格 RGB24 定位格：R ∈ [6..11]，G ∈ [1..255]，B ∈ [1..6]（容量档位方案数）。
    @inline(__always)
    static func decodeRgbSpellMarker(_ px: (r: UInt8, g: UInt8, b: UInt8)) -> (step: Int, capacity: Int)? {
        let r = Int(px.r), g = Int(px.g), b = Int(px.b)
        guard r >= MainPixelLayout.rgbMarkerBaseRed && r <= MainPixelLayout.rgbMarkerMaxRed,
              g >= 1,
              b >= MainPixelLayout.minCapacityTierSchemes && b <= MainPixelLayout.maxCapacityTierSchemes else {
            return nil
        }
        let step = (r - MainPixelLayout.rgbMarkerBaseRed) * MainPixelLayout.schemeSpan + g
        let capacity = b * MainPixelLayout.schemeSpan
        guard step >= 1 && step < capacity && capacity <= topRowBlockCount else { return nil }
        return (step, capacity)
    }

    static func findAnchorX(_ buffer: PixelBuffer, y: Int) -> Int? {
        for x in 0..<min(topRowStartSearchWidth, buffer.width) {
            if let decoded = decodeTopRowBlock(buffer.rgb(x: x, y: y)), decoded.step == 1 {
                return x
            }
        }
        return nil
    }

    @inline(__always)
    private static func matchesRowStart(_ c: (r: UInt8, g: UInt8, b: UInt8), kind: IndexedRowKind) -> Bool {
        switch kind {
        case .main:
            return decodeTopRowBlock(c)?.step == 1
        case .nameplate:
            return isNameplateRowStartMarker(c)
        case .group:
            return isGroupRowStartMarker(c)
        }
    }

    @inline(__always) static func isGroupHealthStartMarker(_ c: (r: UInt8, g: UInt8, b: UInt8)) -> Bool {
        c.r == 0 && Int(c.g) == GroupStateLayout.healthRowStartGreen && Int(c.b) == GroupStateLayout.healthRowStartBlue
    }
    @inline(__always) static func isNameplateRowStartMarker(_ c: (r: UInt8, g: UInt8, b: UInt8)) -> Bool {
        c.r == 0 && Int(c.g) == NameplateStateLayout.rowStartGreen && Int(c.b) == NameplateStateLayout.rowStartBlue
    }
    @inline(__always) static func isGroupRowStartMarker(_ c: (r: UInt8, g: UInt8, b: UInt8)) -> Bool {
        c.r == 0 && Int(c.g) == GroupStateLayout.rowStartGreen && Int(c.b) == GroupStateLayout.rowStartBlue
    }
    @inline(__always) static func isTopGuideMarker(_ c: (r: UInt8, g: UInt8, b: UInt8)) -> Bool {
        c.r == MainPixelLayout.topGuideRed
            && c.g == MainPixelLayout.topGuideGreen
            && c.b == MainPixelLayout.topGuideBlue
    }
    @inline(__always) static func isTopRowEndMarker(_ c: (r: UInt8, g: UInt8, b: UInt8)) -> Bool { c.r == 255 && c.g == 0 && c.b == 0 }
    @inline(__always) static func isRedMarker(_ c: (r: UInt8, g: UInt8, b: UInt8)) -> Bool { c.r == 1 && c.g == 0 && c.b == 0 }
    @inline(__always) static func isRedGreenMarker(_ c: (r: UInt8, g: UInt8, b: UInt8)) -> Bool { c.r == 1 && c.g == 1 && c.b == 0 }
    @inline(__always) static func isWhite(_ c: (r: UInt8, g: UInt8, b: UInt8)) -> Bool { c.r == 255 && c.g == 255 && c.b == 255 }
    @inline(__always) static func isGrayEndMarker(_ c: (r: UInt8, g: UInt8, b: UInt8)) -> Bool { c.r == 200 && c.g == 200 && c.b == 200 }

    public static func findCountBarsMarkerY(_ buffer: PixelBuffer, startRow: Int = 0) -> Int? {
        for y in startRow..<buffer.height where isRedMarker(buffer.rgb(x: 0, y: y)) { return y }
        return nil
    }

    public static func scanLeftMarkerRow(_ buffer: PixelBuffer, y: Int) -> [Int: Int] {
        var barData: [Int: Int] = [:]
        var segIndex = 0
        var x = 0
        var pendingRed = false
        let width = buffer.width
        while x < width {
            let color = buffer.rgb(x: x, y: y)
            if isGrayEndMarker(color) { break }
            if pendingRed && isRedGreenMarker(color) {
                pendingRed = false
                segIndex += 1
                let (value, nextX) = consumeValueFrom(buffer, y: y, fromX: x + 1, alreadySawWhite: false)
                barData[segIndex] = max(0, value - 1)
                x = nextX
                continue
            }
            if isRedMarker(color) {
                pendingRed = true
                x += 1
                continue
            }
            if isWhite(color) {
                let prevWhite = x > 0 && isWhite(buffer.rgb(x: x - 1, y: y))
                if !prevWhite {
                    pendingRed = false
                    segIndex += 1
                    let (value, nextX) = consumeValueFrom(buffer, y: y, fromX: x + 1, alreadySawWhite: true)
                    barData[segIndex] = max(0, value - 1)
                    x = nextX
                    continue
                }
            }
            x += 1
        }
        return barData
    }

    private static func consumeValueFrom(_ buffer: PixelBuffer, y: Int, fromX: Int, alreadySawWhite: Bool) -> (Int, Int) {
        var sx = fromX
        var needWhite = !alreadySawWhite
        while sx < buffer.width {
            let c = buffer.rgb(x: sx, y: y)
            if isGrayEndMarker(c) { return (0, buffer.width) }
            if isRedMarker(c) { return (0, sx) }
            if needWhite {
                if isWhite(c) { needWhite = false }
                sx += 1
                continue
            }
            if isWhite(c) { sx += 1; continue }
            return (Int(c.g), sx + 1)
        }
        return (0, buffer.width)
    }

    public static func scanHealAbsorbGrid(_ buffer: PixelBuffer, markerY: Int) -> [Int: Int] {
        var result: [Int: Int] = [:]
        var rowsSeen = Set<Int>()
        var y = markerY + 1
        var emptyStreak = 0
        while y < buffer.height, emptyStreak < 4 {
            var foundAny = false
            var x = 0
            while x < buffer.width {
                let color = buffer.rgb(x: x, y: y)
                if !isWhite(color) { x += 1; continue }
                if x > 0 && isWhite(buffer.rgb(x: x - 1, y: y)) { x += 1; continue }
                let (px, nextX) = consumeHealAbsorbPixel(buffer, y: y, fromX: x + 1)
                if let px {
                    let unit = Int(px.b)
                    let logicalRow = Int(px.r)
                    if unit >= 1 && unit <= healAbsorbMaxUnits && logicalRow < healAbsorbMaxRows {
                        result[unit] = max(0, Int(px.g) - 1)
                        rowsSeen.insert(logicalRow)
                        foundAny = true
                    }
                }
                x = nextX
            }
            emptyStreak = foundAny ? 0 : emptyStreak + 1
            if rowsSeen.count >= healAbsorbMaxRows && !foundAny { break }
            y += 1
        }
        return result
    }

    private static func consumeHealAbsorbPixel(_ buffer: PixelBuffer, y: Int, fromX: Int) -> ((r: UInt8, g: UInt8, b: UInt8)?, Int) {
        var sx = fromX
        while sx < buffer.width {
            let c = buffer.rgb(x: sx, y: y)
            if isWhite(c) { sx += 1; continue }
            return (c, sx + 1)
        }
        return (nil, buffer.width)
    }
}
