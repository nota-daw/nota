# Contract: Mosaic program text, SF2 additions

The grammar is in `MosaicProgram.h` (`parseProgram`). Two additions; both are optional
keys, so a build without them skips them (an older build would treat the `.sf2` as an audio
file, fail to decode it and count the samples missing).

## `file` record

```text
file <escaped ref> sf2=<index>
```

- `<escaped ref>`: the `.sf2` path, %-escaped as every ref is; resolved by `resolve()` as
  today (absolute path, or a `<root>:` ref).
- `sf2=<index>`: the 0-based index into the file's `shdr` table. Absent or negative → the
  ref is an ordinary audio file.
- Loader: reads frames `[start, end)` of that sample from `smpl` (16-bit) and, when the file
  has an `sm24` chunk of the right size, its low bytes; mono; sample rate from `shdr`.
- Cache key: `<resolved path>#<index>`.
- Errors (index out of range, ROM sample, SF3-compressed sample, bad chunk): the file
  counts as missing; the rest of the program loads.

## `source` record

```text
source sf2 <escaped path> <bank>:<program>
```

Informational for the engine; the managed side uses it for the preset picker, the source
tag ("SF2") and relinking.

## Example

```text
mosaic 1
name Grand%20Piano
source sf2 C:/SoundFonts/GeneralUser.sf2 0:0
file C:/SoundFonts/GeneralUser.sf2 sf2=12
file C:/SoundFonts/GeneralUser.sf2 sf2=13
group gain=0 tune=0 rr=0 seq=1 name=Piano
zone f=0 g=0 root=60 klo=0 khi=63 vlo=0 vhi=127 tune=-3 gain=-1.5 pan=-1 s=0 e=-1 lm=1 ls=81230 le=91004
zone f=1 g=0 root=60 klo=0 khi=63 vlo=0 vhi=127 tune=-3 gain=-1.5 pan=1 s=0 e=-1 lm=1 ls=81230 le=91004
```
