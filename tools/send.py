"""Runs a compiled snippet in the test game: send.py DLL [SECONDS]. The folder $SSSS_BOX is the only connection to it."""
import os, sys, time
box = os.environ["SSSS_BOX"]; name = os.path.join(box, "%d-%d" % (os.getpid(), time.time_ns()))
with open(name + ".tmp", "w") as f: f.write(sys.argv[1])
os.rename(name + ".tmp", name + ".cmd")
end = time.time() + (float(sys.argv[2]) if len(sys.argv) > 2 else 60)
while time.time() < end:
    if os.path.exists(name + ".out"):
        with open(name + ".out", encoding="utf-8") as f: print(f.read())
        os.remove(name + ".out"); sys.exit()
    time.sleep(0.02)
if os.path.exists(name + ".cmd"): os.remove(name + ".cmd")
sys.exit("no answer in time")
