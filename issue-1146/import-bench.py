import ctypes as c
import os
import sys
import time

lib = c.CDLL(sys.argv[1])
P, I, L, F, D = c.c_void_p, c.c_int32, c.c_int64, c.c_float, c.c_double

def bind(name, result, *args):
    fn = getattr(lib, 'nota_' + name)
    fn.restype = result
    fn.argtypes = args
    return fn

open_job = bind('audio_import_open', P, c.c_char_p)
close = bind('audio_import_close', None, P)
step = bind('audio_import_step', I, P, L)
peaks = bind('audio_import_peaks', I, P, c.POINTER(F), I)
analyze = bind('audio_import_analyze', I, P, P)
create = bind('engine_create', P)
destroy = bind('engine_destroy', None, P)
track = bind('engine_add_audio_track', I, P)
add = bind('track_add_imported_clip', I, P, I, P, D)
defer = bind('engine_set_defer_warp_build', None, P, I)
warp = bind('clip_auto_warp_bpm', D, P, I, I, D)
poll = bind('engine_warp_build_poll', L, P)

def timed(fn, *args):
    start = time.perf_counter()
    result = fn(*args)
    return result, (time.perf_counter() - start) * 1000

start = time.perf_counter()
job = open_job(sys.argv[2].encode())
assert job
while (rc := step(job, 131072)) == 1:
    pass
assert rc == 0
decode_ms = (time.perf_counter() - start) * 1000
out = (F * 4096)()
count, peaks_ms = timed(peaks, job, out, 2048)
assert count == 2048
analysis = c.create_string_buffer(512)
analysis_ms = float('nan')
if not os.environ.get('NOTA_SKIP_ANALYSIS'):
    rc, analysis_ms = timed(analyze, job, analysis)
    assert rc == 0
engine = create()
t = track(engine)
clip = add(engine, t, job, 0)
assert clip >= 0
defer(engine, 1)
assert warp(engine, t, clip, 100) > 0
defer(engine, 0)
start = time.perf_counter()
while poll(engine) > 0:
    if time.perf_counter() - start > 60:
        raise RuntimeError('warp did not finish')
    time.sleep(0.015)
warp_ms = (time.perf_counter() - start) * 1000
print(f'{decode_ms:.2f},{peaks_ms:.2f},{analysis_ms:.2f},{warp_ms:.2f}', flush=True)
destroy(engine)
close(job)
