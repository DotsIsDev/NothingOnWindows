using System.Diagnostics;

namespace NothingOnWindows.Core;

internal sealed class AudioSpectrum
{
    public const int BarCount = 64;
    private const int FftSize = 4096;
    private const int HopSize = 1024;
    private const int BinCount = FftSize / 2 + 1;
    private const double NoiseFloorDb = -66;
    private const double PeakDb = -6;

    private readonly object sync = new();
    private readonly float[] window = new float[FftSize];
    private readonly int[] reversed = new int[FftSize];
    private readonly float[] cos = new float[FftSize / 2];
    private readonly float[] sin = new float[FftSize / 2];
    private readonly float[] real = new float[FftSize];
    private readonly float[] imaginary = new float[FftSize];
    private readonly float[] binPowers = new float[BinCount];
    private readonly float[] levels = new float[BarCount];
    private readonly double[] bandEdges = new double[BarCount + 1];
    private readonly double amplitudeScaleSquared;

    private float[][] samples = [];
    private int sampleRate;
    private int writePosition;
    private int pendingFrames;
    private long lastSamples;
    private long lastUpdate;

    public AudioSpectrum()
    {
        double windowSum = 0;
        for (int i = 0; i < FftSize; i++)
        {
            window[i] = (float)(0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (FftSize - 1)));
            windowSum += window[i];
            if (i > 0)
                reversed[i] = (reversed[i >> 1] >> 1) | ((i & 1) * (FftSize / 2));
        }
        for (int i = 0; i < cos.Length; i++)
        {
            double angle = -2 * Math.PI * i / FftSize;
            cos[i] = (float)Math.Cos(angle);
            sin[i] = (float)Math.Sin(angle);
        }
        amplitudeScaleSquared = Math.Pow(2 / windowSum, 2);
    }

    public void AddSamples(float[] interleaved, int sampleRate, int channels)
    {
        if (interleaved == null || sampleRate <= 1 || channels <= 0 || interleaved.Length < channels)
            return;

        lock (sync)
        {
            if (this.sampleRate != sampleRate || samples.Length != channels)
                ResetFormat(sampleRate, channels);
            else if (lastSamples != 0 && Stopwatch.GetElapsedTime(lastSamples).TotalMilliseconds > 250)
                ClearHistory();
            lastSamples = Stopwatch.GetTimestamp();

            int frameCount = interleaved.Length / channels;
            int sampleIndex = 0;
            for (int frame = 0; frame < frameCount; frame++)
            {
                for (int channel = 0; channel < channels; channel++)
                {
                    float sample = interleaved[sampleIndex++];
                    samples[channel][writePosition] = float.IsFinite(sample) ? Math.Clamp(sample, -1f, 1f) : 0;
                }
                writePosition = (writePosition + 1) % FftSize;
                if (++pendingFrames >= HopSize)
                {
                    pendingFrames = 0;
                    Analyze();
                }
            }
        }
    }

    public void CopyLevels(float[] destination)
    {
        ArgumentNullException.ThrowIfNull(destination);

        lock (sync)
        {
            // Some loopback devices stop sending packets when playback is silent.
            double staleMilliseconds = lastUpdate == 0 ? 0 : Stopwatch.GetElapsedTime(lastUpdate).TotalMilliseconds;
            float decay = staleMilliseconds > 800 ? 0 : (float)Math.Exp(-Math.Max(0, staleMilliseconds - 120) / 120);
            int count = Math.Min(destination.Length, BarCount);
            for (int i = 0; i < count; i++)
                destination[i] = levels[i] * decay;
            Array.Clear(destination, count, destination.Length - count);
        }
    }

    private void ResetFormat(int rate, int channels)
    {
        sampleRate = rate;
        samples = new float[channels][];
        for (int channel = 0; channel < channels; channel++)
            samples[channel] = new float[FftSize];
        ClearHistory();

        double highestFrequency = Math.Min(18000, rate / 2.0);
        double lowestFrequency = Math.Min(30, highestFrequency / 2);
        for (int i = 0; i < bandEdges.Length; i++)
        {
            double frequency = lowestFrequency * Math.Pow(highestFrequency / lowestFrequency, (double)i / BarCount);
            bandEdges[i] = Math.Clamp(frequency * FftSize / rate, 1, BinCount - 1);
        }
    }

    private void ClearHistory()
    {
        foreach (float[] channel in samples)
            Array.Clear(channel);
        writePosition = 0;
        pendingFrames = 0;
        lastUpdate = 0;
        Array.Clear(levels);
    }

    private void Analyze()
    {
        Array.Clear(binPowers);
        foreach (float[] channel in samples)
            AccumulateChannel(channel);

        for (int band = 0; band < BarCount; band++)
        {
            double low = bandEdges[band];
            double high = bandEdges[band + 1];
            float peakPower = Math.Max(InterpolatedPower(low), InterpolatedPower(high));
            for (int bin = (int)Math.Ceiling(low); bin <= (int)Math.Floor(high); bin++)
                peakPower = Math.Max(peakPower, binPowers[bin]);

            double decibels = 10 * Math.Log10(peakPower * amplitudeScaleSquared);
            levels[band] = (float)Math.Clamp((decibels - NoiseFloorDb) / (PeakDb - NoiseFloorDb), 0, 1);
        }
        lastUpdate = Stopwatch.GetTimestamp();
    }

    private float InterpolatedPower(double bin)
    {
        int lower = (int)bin;
        int upper = Math.Min(lower + 1, BinCount - 1);
        return binPowers[lower] + (binPowers[upper] - binPowers[lower]) * (float)(bin - lower);
    }

    private void AccumulateChannel(float[] channel)
    {
        // Begin with the oldest sample, including zeros while the buffer fills.
        for (int i = 0; i < FftSize; i++)
            real[reversed[i]] = channel[(writePosition + i) % FftSize] * window[i];
        Array.Clear(imaginary);

        // In-place radix-2 FFT using precomputed bit reversal and rotation factors.
        for (int length = 2; length <= FftSize; length *= 2)
        {
            int half = length / 2;
            int stride = FftSize / length;
            for (int start = 0; start < FftSize; start += length)
            {
                for (int i = 0; i < half; i++)
                {
                    int even = start + i;
                    int odd = even + half;
                    int rotation = i * stride;
                    float oddReal = real[odd] * cos[rotation] - imaginary[odd] * sin[rotation];
                    float oddImaginary = real[odd] * sin[rotation] + imaginary[odd] * cos[rotation];
                    real[odd] = real[even] - oddReal;
                    imaginary[odd] = imaginary[even] - oddImaginary;
                    real[even] += oddReal;
                    imaginary[even] += oddImaginary;
                }
            }
        }

        // The stronger channel in each bin keeps stereo signals from cancelling.
        for (int bin = 1; bin < BinCount; bin++)
        {
            float power = real[bin] * real[bin] + imaginary[bin] * imaginary[bin];
            binPowers[bin] = Math.Max(binPowers[bin], power);
        }
    }
}
