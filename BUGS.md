# Known Bugs

This document lists known bugs in CapturaScreen. For bug reports, please use [GitHub Issues](https://github.com/eldersouza/CapturaScreen/issues).

---

## FFmpeg pipe saturation (v0.9.2 and later)

### Symptom
Long recordings (>3 seconds) at high resolutions (1920x1080, 3840x1080) would freeze mid-way through recording. The capture would continue running but FFmpeg would stop processing frames after approximately 3.76 seconds, resulting in a video file with only ~3-4 seconds of actual content despite the intended recording length.

Additionally, users may observe green flashes or glitchy frames when recording, which are fallback duplicates when the encoder cannot keep up.

### Root cause
The `FFmpegVideoWriter` uses a `SemaphoreSlim` with a limit of 5 pending frames to manage pipe backpressure. Under high-throughput scenarios (especially at 1920x1080 or 3840x1080 resolutions with 30fps), this limit is too restrictive. When FFmpeg cannot consume frames fast enough, the pipe fills up, the semaphore blocks indefinitely, and the capture loop freezes as it waits for a frame to be written.

This is exacerbated by the `-thread_queue_size` option in the FFmpeg input command, which is no longer valid as an input option in FFmpeg 9.x and causes FFmpeg to abort before recording starts.

### Resolution
Fixed in commit `3add169`:

1. **Increased semaphore limit** from 5 to 500 pending frames, allowing FFmpeg to buffer more frames without blocking.
2. **Increased timeout** from 50ms to 100ms for semaphore acquisition, giving FFmpeg more time to process frames.
3. **Added early deadlock detection**: If more than 1000 frames are dropped consecutively (indicating FFmpeg is frozen), the process is terminated with a clear error message to avoid silent failures.
4. **Removed `-thread_queue_size`** from input pipes (required for FFmpeg 9.x compatibility).

### Testing
Verified working for:
- 1920x1080, 30fps, 8-second recording: 8.15s duration, 163 video frames, 308 audio frames, exit=0
- 3840x1080, 30fps, 8-second recording: 8.10s duration, 162 video frames, 307 audio frames, exit=0

### Workaround
If you are still experiencing issues with older FFmpeg builds:
- Use the `-thread_queue_size` input option in your FFmpeg configuration (not supported in FFmpeg 9.x)
- Consider using a codec with better performance for high-resolution recordings (e.g., `mpeg4` instead of `libxvid` for 3840x1080)
- Lower the frame rate to reduce throughput

### Related
- FFmpeg 9.1 (current build used) does not support `-thread_queue_size` as an input option
- libxvid encoder in FFmpeg 9.1 may fail with `Cannot allocate memory` at 3840x1080; `mpeg4` is recommended as an alternative

---

## Other known issues

### libxvid crash at 3840x1080 (FFmpeg 9.1)

Some builds of FFmpeg 9.1 (e.g., from gyan.dev) may fail with `Cannot allocate memory` when encoding to libxvid at 3840x1080 resolution. This is a known limitation of the libxvid encoder in that specific build, and is unrelated to Captura.

**Solution**: Use the `mpeg4` internal codec instead of `libxvid` for recordings at this resolution.
