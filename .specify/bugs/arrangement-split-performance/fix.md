# Arrangement split performance fix

Audio timeline indexing now detects clips already ordered by start beat. It skips sorting both the audio entries and the original-order permutation for those clips. Unsorted clips retain the existing start-beat ordering and original-index tie breaker.
