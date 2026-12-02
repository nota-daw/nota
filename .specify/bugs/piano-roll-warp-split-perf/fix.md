# Warp split performance fix

The split builds the same final clip vector using range insertion on either side of the cut. A cache slice borrows the root owner until publication and copies the source cache's validated input signature, substituting only its new playback window.
