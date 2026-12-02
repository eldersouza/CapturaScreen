# Improvements

## 2026-12-02 — FFmpeg pipe backpressure hardening for large display capture

### Context
Large multi-monitor captures produce very high rawvideo throughput (for example, 3840x1080 NV12 at 30 fps).
The FFmpeg pipe can saturate before the encoder drains the stream. This can cause the muxer to stall and the recording to end prematurely after only a few seconds, even when the output file is valid.

### Current mitigation direction
The current strategy is to keep the normal pipeline behavior for small/medium captures and selectively enable an aggressive backpressure mode for high-throughput captures only.

Planned behavior for high-throughput captures:
- queue of 1 frame only
- timeout around 5–10 ms
- drop the frame immediately if the pipe is saturated
- keep only the most recent frame instead of accumulating backlog
- avoid retrying blocked writes that would freeze the capture loop
- only reduce the input fps as a last resort for extreme cases

### Why this is selective
This avoids degrading normal recordings such as:
- single monitor captures
- app or window recordings
- region captures
- small or medium resolutions

It only activates when the rawvideo throughput is high enough to risk pipe saturation and output truncation.

### Notes
The pipeline remains direct to FFmpeg through named pipes; this is the correct architecture for live capture.
The key is not to avoid the pipe, but to make the capture loop adaptive when the input stream exceeds the encoder's drain rate.
