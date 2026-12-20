using NAudio.Dsp;

namespace Core;

// 短时频谱归一化后比较时序；音量变化不会改变匹配结果。
internal sealed class SoundFingerprint
{
    public const int SampleRate = 16000;
    internal const int Window = 512;
    internal const int Hop = 160;
    internal const int Bands = 32;
    [ThreadStatic] private static Complex[]? _fftScratch;
    private static readonly float[] WindowWeights = Enumerable.Range(0, Window)
        .Select(i => (float)(0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (Window - 1)))).ToArray();
    private static readonly (int Start, int End)[] BandRanges = Enumerable.Range(0, Bands).Select(band =>
    {
        var start = Math.Max(2, (int)Math.Pow(256, (double)band / Bands));
        return (start, Math.Min(Math.Max(start + 1, (int)Math.Pow(256, (double)(band + 1) / Bands)), Window / 2));
    }).ToArray();
    public required float[][] Frames { get; init; }

    public static SoundFingerprint Create(float[] samples)
    {
        var frames = new List<float[]>();
        for (var i = 0; i + Window <= samples.Length; i += Hop)
            frames.Add(Analyze(samples.AsSpan(i, Window)));
        var first = frames.FindIndex(frame => frame[Bands] > 0.00001f);
        var last = frames.FindLastIndex(frame => frame[Bands] > 0.00001f);
        if (first < 0 || last - first < 12)
            throw new InvalidOperationException("音效太短或没有可识别的声音，请使用至少 0.15 秒的清晰音效。");
        // 最多比较前 0.8 秒，避免等钓鱼音效的数秒尾音播完才响应。
        return new SoundFingerprint { Frames = frames.Skip(first).Take(Math.Min(80, last - first + 1)).ToArray() };
    }

    internal static float[] Analyze(ReadOnlySpan<float> samples)
    {
        var result = new float[Bands + 1];
        AnalyzeInto(samples, result);
        return result;
    }

    internal static void AnalyzeInto(ReadOnlySpan<float> samples, float[] result)
    {
        var fft = _fftScratch ??= new Complex[Window];
        var energy = 0f;
        for (var i = 0; i < Window; i++)
        {
            energy += samples[i] * samples[i];
            fft[i].X = samples[i] * WindowWeights[i];
            fft[i].Y = 0;
        }
        FastFourierTransform.FFT(true, 9, fft);
        for (var band = 0; band < Bands; band++)
        {
            var (start, end) = BandRanges[band];
            var sum = 0f;
            for (var i = start; i < end; i++)
                sum += fft[i].X * fft[i].X + fft[i].Y * fft[i].Y;
            result[band] = MathF.Sqrt(sum);
        }
        float normSquared = 0;
        for (var i = 0; i < Bands; i++) normSquared += result[i] * result[i];
        var norm = MathF.Sqrt(normSquared);
        if (norm > 1e-10f)
            for (var i = 0; i < Bands; i++) result[i] /= norm;
        result[Bands] = energy / Window;
    }

    internal double Match(IReadOnlyList<float[]> frames, int offset)
    {
        double score = 0;
        double energyDot = 0, referenceEnergy = 0, actualEnergy = 0;
        var audible = 0;
        for (var i = 0; i < Frames.Length; i++)
        {
            var reference = Frames[i];
            var actual = frames[offset + i];
            energyDot += Math.Sqrt(reference[Bands] * actual[Bands]);
            referenceEnergy += reference[Bands];
            actualEnergy += actual[Bands];
            if (reference[Bands] < 0.00001f) continue;
            audible++;
            if (actual[Bands] < 0.00000001f) continue;
            for (var band = 0; band < Bands; band++) score += reference[band] * actual[band];
        }
        var envelope = referenceEnergy > 0 && actualEnergy > 0
            ? energyDot / Math.Sqrt(referenceEnergy * actualEnergy) : 0;
        return audible == 0 ? 0 : score / audible * 0.75 + envelope * 0.25;
    }
}
