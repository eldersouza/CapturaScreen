using System;

namespace Captura.Video
{
    /// <summary>
    /// Identifies the hardware backend required by a video codec.
    /// </summary>
    public enum EncoderHardwareType
    {
        /// <summary>Software encoder, always available.</summary>
        Cpu,

        /// <summary>Intel QuickSync hardware encoder (e.g. h264_qsv, hevc_qsv).</summary>
        IntelQsv,

        /// <summary>NVIDIA NVENC hardware encoder (e.g. h264_nvenc, hevc_nvenc).</summary>
        NvidiaNvenc,

        /// <summary>AMD AMF hardware encoder (e.g. h264_amf, hevc_amf).</summary>
        AmdAmf
    }

    /// <summary>
    /// Marks an <see cref="IVideoWriterItem"/> that depends on a specific hardware encoder.
    /// Used to gray out codecs whose hardware is not available on the current machine.
    /// </summary>
    public interface IHardwareCodec
    {
        /// <summary>The hardware backend required by this codec.</summary>
        EncoderHardwareType HardwareType { get; }

        /// <summary>The ffmpeg encoder name used for detection (e.g. "h264_qsv").</summary>
        string FFmpegEncoderName { get; }
    }

    /// <summary>
    /// Exposes availability state for combobox items so the UI can gray out unsupported codecs.
    /// </summary>
    public interface IVideoWriterAvailability
    {
        bool IsAvailable { get; set; }

        string UnavailableReason { get; set; }
    }
}
