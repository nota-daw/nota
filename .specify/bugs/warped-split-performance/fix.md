# Warped split performance fix

The engine skips tempo-warp publication checks when a graph has neither a tempo map nor possible retained timing. The split fade mixer checks cache bounds once for the unity-sustain span and keeps the existing per-frame fade processing at both edges. Retained clip entries still use a duration in seconds.
