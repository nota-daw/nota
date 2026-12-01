import ctypes as c
from pathlib import Path
import sys
import time

lib = c.CDLL(str(Path(sys.argv[1]).resolve()))
path = str(Path(sys.argv[2]).resolve()).encode()
transport_running = sys.argv[3] == 'playing'
P, I, L, F, D = c.c_void_p, c.c_int32, c.c_int64, c.c_float, c.c_double
RATE = 48000
BLOCK = 8000

def bind(name, result, *args):
    function = getattr(lib, 'nota_' + name)
    function.restype = result
    function.argtypes = args
    return function

class Stats(c.Structure):
    _fields_ = [('streams', I)] + [(name, L) for name in (
        'threshold', 'cache_bytes', 'sample_bytes', 'faulted', 'async_reads', 'sync_reads', 'underruns'
    )]

create = bind('engine_create', P)
destroy = bind('engine_destroy', None, P)
add_track = bind('engine_add_audio_track', I, P)
open_import = bind('audio_import_open', P, c.c_char_p)
close_import = bind('audio_import_close', None, P)
step = bind('audio_import_step', I, P, L)
add_clip = bind('track_add_imported_clip', I, P, I, P, D)
play = bind('transport_play', I, P)
stop = bind('transport_stop', I, P)
seek = bind('transport_seek', I, P, D)
bpm = bind('transport_set_bpm', I, P, D)
defer = bind('engine_set_defer_warp_build', None, P, I)
warp = bind('clip_auto_warp_bpm', D, P, I, I, D)
poll = bind('engine_warp_build_poll', L, P)
render = bind('engine_render_offline_at', I, P, c.POINTER(F), I, D)
stats = bind('engine_streaming_stats', I, P, c.POINTER(Stats))

engine = create()
assert engine
try:
    output = (F * (2 * BLOCK))()
    assert render(engine, output, 64, RATE) == 0
    assert bpm(engine, 120) == 0
    assert render(engine, output, 64, RATE) == 0
    track = add_track(engine)
    job = open_import(path)
    assert job
    try:
        while (result := step(job, 131072)) == 1:
            pass
        assert result == 0
        clip = add_clip(engine, track, job, 0)
        assert clip >= 0
    finally:
        close_import(job)
    if transport_running:
        assert play(engine) == 0
        assert render(engine, output, 256, RATE) == 0
    before, after = Stats(), Stats()
    assert stats(engine, c.byref(before)) == 0 and before.streams == 1

    defer(engine, 1)
    assert warp(engine, track, clip, 100) == 100
    defer(engine, 0)
    started = time.monotonic()
    while poll(engine) > 0:
        if time.monotonic() - started > 60:
            raise TimeoutError('Warp cache did not finish')
        time.sleep(0.001)
    elapsed_ms = (time.monotonic() - started) * 1000
    assert stats(engine, c.byref(after)) == 0

    assert stop(engine) == 0
    assert seek(engine, 0) == 0
    assert play(engine) == 0
    quiet_sections = 0
    for _ in range(149):
        peak = 0.0
        for _ in range(RATE // BLOCK):
            assert render(engine, output, BLOCK, RATE) == 0
            peak = max(peak, max(abs(output[i]) for i in range(0, len(output), 32)))
        if peak < 0.005:
            quiet_sections += 1
    print(f'{elapsed_ms:.2f},{quiet_sections},{after.underruns - before.underruns}')
finally:
    destroy(engine)
