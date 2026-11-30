import ctypes as c
import sys
import time

lib = c.CDLL(sys.argv[1])
P, I, L, F, D = c.c_void_p, c.c_int32, c.c_int64, c.c_float, c.c_double

def bind(name, result, *args):
    fn = getattr(lib, 'nota_' + name)
    fn.restype = result
    fn.argtypes = args
    return fn

class Stats(c.Structure):
    _fields_ = [('streams', I)] + [(name, L) for name in ('threshold', 'cache', 'samples', 'faulted', 'async_reads', 'sync_reads', 'underruns')]

open_job = bind('audio_import_open', P, c.c_char_p)
close = bind('audio_import_close', None, P)
step = bind('audio_import_step', I, P, L)
read_peaks = bind('audio_import_peaks', I, P, c.POINTER(F), I)
read_table = bind('audio_import_peak_table', L, P, c.POINTER(F), L)
seed_table = bind('audio_import_seed_peak_table', I, P, c.POINTER(F), L)
create = bind('engine_create', P)
destroy = bind('engine_destroy', None, P)
track = bind('engine_add_audio_track', I, P)
add = bind('track_add_imported_clip', I, P, I, P, D)
get_levels = bind('clip_get_levels', I, P, I, I, I, D, D, c.POINTER(F), c.POINTER(F), I)
stats = bind('engine_streaming_stats', I, P, c.POINTER(Stats))

def decode(seed):
    start = time.perf_counter()
    job = open_job(sys.argv[2].encode())
    assert job
    if seed is not None:
        assert seed_table(job, seed, len(seed))
    while (rc := step(job, 131072)) == 1:
        pass
    assert rc == 0
    return job, (time.perf_counter() - start) * 1000

job, cold_ms = decode(None)
table = (F * read_table(job, None, 0))()
assert read_table(job, table, len(table)) == len(table)
close(job)
job, warm_ms = decode(table)
peaks, rms = (F * 4096)(), (F * 2048)()
start = time.perf_counter()
assert read_peaks(job, peaks, 2048) == 2048
final_waveform_ms = (time.perf_counter() - start) * 1000
e = create()
t = track(e)
start = time.perf_counter()
clip = add(e, t, job, 0)
place_ms = (time.perf_counter() - start) * 1000
assert clip >= 0
before, after = Stats(), Stats()
assert stats(e, c.byref(before)) == 0
start = time.perf_counter()
assert get_levels(e, t, clip, int(sys.argv[3]), 0, 0, peaks, rms, 2048) == 2048
assert max(peaks) > 0.02 and max(rms) > 0.01
show_ms = (time.perf_counter() - start) * 1000
assert stats(e, c.byref(after)) == 0
print(f'{cold_ms:.2f},{warm_ms:.2f},{final_waveform_ms:.2f},{place_ms:.2f},{show_ms:.2f},{after.sync_reads - before.sync_reads}')
destroy(e)
close(job)
