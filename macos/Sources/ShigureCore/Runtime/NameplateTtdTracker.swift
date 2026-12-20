import Foundation

/// 为每个姓名板槽位（1..40）维护最近 15 秒生命值样本，自适应窗口（5s/10s/15s）线性回归并 2s 指数平滑掉血速度。
/// 暂时无法估算时最多沿用 3 秒；姓名板消失、死亡或时钟跳变时立即清空。
/// 目标/焦点/首领1–5 TTD 直接转发映射槽位结果。
public final class NameplateTtdTracker: @unchecked Sendable {
    private static let historySeconds: Double = 15
    private static let minSpanSeconds: Double = 1
    private static let estimateRetentionSeconds: Double = 3
    private static let smoothingSeconds: Double = 2
    private static let windowSeconds: [Double] = [5, 10, 15]

    private struct HpSample {
        let at: Date
        let health: Int
    }

    private final class SlotHistory {
        var samples: [HpSample] = []
        var lossPerSecond: Double?
        var lastEstimateAt: Date?
    }

    private var history: [Int: SlotHistory] = [:]

    public init() {}

    public func clear() {
        history.removeAll()
    }

    public func apply(to state: inout GameState, now: Date = Date()) {
        for slot in 1...NameplateStateLayout.slotCount {
            let key = String(slot)
            guard var plate = state.nameplates[key] else {
                history.removeValue(forKey: slot)
                continue
            }
            let present = (plate["存在"] ?? nil)?.boolValue ?? false
            let health: Int = {
                if case .int(let hp) = (plate["生命值"] ?? nil) { return hp }
                return 0
            }()
            if !present || health <= 0 {
                history.removeValue(forKey: slot)
                plate.removeValue(forKey: "TTD")
                state.nameplates[key] = plate
                continue
            }
            if let seconds = updateSlot(slot: slot, health: health, now: now) {
                plate["TTD"] = .int(seconds)
            } else {
                plate.removeValue(forKey: "TTD")
            }
            state.nameplates[key] = plate
        }
        forwardUnitAliases(to: &state)
    }

    private func forwardUnitAliases(to state: inout GameState) {
        for alias in NameplateStateLayout.unitTtdAliases {
            state.values.removeValue(forKey: alias.ttdField)
            let mappedSlot = state.getInt(alias.mappingField, default: 0)
            guard (1...NameplateStateLayout.slotCount).contains(mappedSlot),
                  let plate = state.nameplates[String(mappedSlot)],
                  case .int(let seconds) = (plate["TTD"] ?? nil) else { continue }
            state.values[alias.ttdField] = .int(seconds)
        }
    }

    private func updateSlot(slot: Int, health: Int, now: Date) -> Int? {
        let slotHistory = history[slot] ?? {
            let h = SlotHistory()
            history[slot] = h
            return h
        }()

        if let last = slotHistory.samples.last {
            let dt = now.timeIntervalSince(last.at)
            if dt < 0 || dt > Self.historySeconds {
                slotHistory.samples.removeAll()
                slotHistory.lossPerSecond = nil
                slotHistory.lastEstimateAt = nil
            }
        }

        slotHistory.samples.append(HpSample(at: now, health: health))
        let cutoff = now.addingTimeInterval(-Self.historySeconds)
        if let firstKeep = slotHistory.samples.firstIndex(where: { $0.at >= cutoff }), firstKeep > 0 {
            slotHistory.samples.removeFirst(firstKeep)
        }

        var measuredLoss: Double?
        for window in Self.windowSeconds {
            let windowStart = now.addingTimeInterval(-window)
            if let startIdx = slotHistory.samples.firstIndex(where: { $0.at >= windowStart }),
               let loss = computeLossPerSecond(samples: slotHistory.samples, startIndex: startIdx) {
                measuredLoss = loss
                break
            }
        }

        if let currentLoss = measuredLoss {
            if let prevLoss = slotHistory.lossPerSecond,
               let prevAt = slotHistory.lastEstimateAt,
               now.timeIntervalSince(prevAt) <= Self.estimateRetentionSeconds {
                let dt = max(0, now.timeIntervalSince(prevAt))
                let weight = 1.0 - exp(-dt / Self.smoothingSeconds)
                slotHistory.lossPerSecond = prevLoss + weight * (currentLoss - prevLoss)
            } else {
                slotHistory.lossPerSecond = currentLoss
            }
            slotHistory.lastEstimateAt = now
        } else if let prevAt = slotHistory.lastEstimateAt,
                  now.timeIntervalSince(prevAt) <= Self.estimateRetentionSeconds {
            // 保留旧掉血速率但不续期
        } else {
            slotHistory.lossPerSecond = nil
            slotHistory.lastEstimateAt = nil
        }

        guard let loss = slotHistory.lossPerSecond, loss > 0 else { return nil }
        let estimated = ceil(Double(health) / loss)
        guard estimated.isFinite else { return nil }
        return Int(min(Double(Int.max), estimated))
    }

    private func computeLossPerSecond(samples: [HpSample], startIndex: Int) -> Double? {
        let count = samples.count - startIndex
        guard count >= 2 else { return nil }
        let first = samples[startIndex]
        let last = samples[samples.count - 1]
        let span = last.at.timeIntervalSince(first.at)
        guard span >= Self.minSpanSeconds, last.health < first.health else { return nil }

        let n = Double(count)
        var sumX = 0.0, sumY = 0.0, sumXY = 0.0, sumXX = 0.0
        for i in startIndex..<samples.count {
            let x = samples[i].at.timeIntervalSince(first.at)
            let y = Double(samples[i].health)
            sumX += x
            sumY += y
            sumXY += x * y
            sumXX += x * x
        }
        let denom = n * sumXX - sumX * sumX
        guard denom > 0 else { return nil }
        let slope = (n * sumXY - sumX * sumY) / denom
        guard slope < 0, slope.isFinite else { return nil }
        return -slope
    }
}
