# Check long WAV exports

1. Run the platform build, including the WAV smoke checks.
2. Export a stereo master at 96 kHz in 32-bit float for 5,700 seconds.
   Confirm RF64, 547,200,000 frames and a readable final frame with libsndfile.
3. Repeat with a float stem, a normalized float stem and a normalized 16-bit
   master. The last case reads an RF64 temporary file but writes a 2,188,800,044-byte
   RIFF file. Check the same frame count, the last frame and temporary file removal.
   A short export must keep its 44-byte header and omit any samples past the range.
4. For writer timing, use the same local disk, 8,192-frame blocks, 90 seconds of
   stereo samples at 48 kHz, one warm-up and seven timed files per format. Check
   the median and compare each deterministic file byte for byte.
