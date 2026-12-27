namespace DanmakuLite.Speech.Recognition;

// SenseVoice 按段识别。每 1.2 秒刷新当前句，遇到停顿或连续 8 秒时定稿。
internal sealed class SpeechSegment(Func<float[], string> decode, Action<string, bool> report)
{
    private const int FrameSize = PcmFrameReader.SamplesPerFrame;
    private const int PartialFrames = 12;
    private const int SilenceFrames = 6;
    private const int MaxFrames = 80;
    private const float QuietRms = 0.003f;
    private readonly float[] _samples = new float[FrameSize * MaxFrames];
    private int _count;
    private int _active;
    private int _quiet;
    private string _previous = "";

    internal void Append(float[] frame)
    {
        float energy = 0;
        foreach (float sample in frame)
        {
            energy += sample * sample;
        }

        if (energy < QuietRms * QuietRms * frame.Length)
        {
            if (_active == 0)
            {
                // 只保留起音前的最后一帧，不对持续静音重复推理。
                frame.CopyTo(_samples, 0);
                _count = 1;
                return;
            }
            _quiet++;
        }
        else
        {
            _active++;
            _quiet = 0;
        }

        frame.CopyTo(_samples, _count * FrameSize);
        _count++;
        if (_count == MaxFrames || _quiet == SilenceFrames)
        {
            Finish();
        }
        else if (_count % PartialFrames == 0 && _quiet == 0 && _active >= 2)
        {
            Recognize(false);
        }
    }

    internal void Finish()
    {
        // 忽略孤立的冲击声，并限制每次推理用到的尾部静音长度。
        if (_active >= 2)
        {
            Recognize(true);
        }

        _count = _active = _quiet = 0;
        _previous = "";
    }

    private void Recognize(bool final)
    {
        int frames = _count - Math.Max(0, _quiet - 2);
        string text = decode(_samples[..(frames * FrameSize)]);
        if (text.Length == 0 && final)
        {
            text = _previous;
        }

        if (text.Length == 0 || !final && text == _previous)
        {
            return;
        }

        _previous = text;
        report(text, final);
    }
}
