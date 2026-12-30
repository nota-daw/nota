# Contract: generator servers

Both listen on `127.0.0.1:<free port>`. `GET /health` answers 200 when ready.
`GET /job?id=N` → `{"status":"running|done|failed|cancelled"}`. `POST /job?id=N&cancel=1` cancels.

**am-server** `--lm F --dit F --decoder F --host 127.0.0.1 --port P`
`POST /synth` `{caption, bpm, keyscale, timesignature, duration, seed, lm_seed, lyrics, language, output_format:"wav16"}` → `{"id":N}`; the WAV is `GET /job?id=N&stream=0`.

**ace-server** `--models DIR --host 127.0.0.1 --port P`
`POST /lm` with the request and `lm_model`, `synth_model`, `vocal_language`, `use_cot_caption:false` → job → `&result=1` gives `[request]` with `audio_codes`. Codes are checked: too few, over 5 % invalid or under 8 distinct means another try (three in all, `lm_seed` + 100000 each).
`POST /synth` with that request → job → `&result=1` gives multipart whose first part is the WAV.

Duration asked: the longer of 12 s and the length plus four bars.
