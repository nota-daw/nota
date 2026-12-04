# Duplicate drag verification

A headless pointer test created a modifier-drag duplicate preview, refreshed the editor, then sent another pointer move and release. The older build threw on the move after refreshing the original note list. The fixed build completed both a refresh with a new recorded note and a refresh with the same notes, preserving the refreshed list and issuing zero commits.
