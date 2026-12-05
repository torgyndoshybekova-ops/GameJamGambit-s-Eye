# Finishes the trailer: score from the capture cues, fades, mux. Run after the build has recorded trailer_raw.mp4.
# usage: python trailer.py <capture dir with trailer_raw.mp4 and run.log> <ffmpeg.exe> <out.mp4>
import os, re, subprocess, sys

src, ffmpeg, out = sys.argv[1:4]
here = os.path.dirname(os.path.abspath(__file__))
raw = os.path.join(src, 'trailer_raw.mp4')
log = open(os.path.join(src, 'run.log'), encoding='utf-8', errors='replace').read()

# "[GambitCapture] cue 45,80 caption БОЙ С ГЛАЗОМ" -> "45.80 БОЙ С ГЛАЗОМ"
cues = [f"{m.group(1).replace(',', '.')} {m.group(2).strip()}"
        for m in re.finditer(r'\[GambitCapture\] cue (\d+[.,]\d+) (?:caption|title) (.+)', log)]
frames = int(re.search(r'\[GambitCapture\] done: .* frames (\d+)', log).group(1))
length = frames / 30.0
print(f'{length:.1f} s, {len(cues)} cues')

score = os.path.join(src, 'score.wav')
subprocess.run([sys.executable, os.path.join(here, 'score.py'), score, f'{length:.2f}', ';'.join(cues)], check=True)

fade_out = max(0.0, length - 1.2)
subprocess.run([ffmpeg, '-y', '-loglevel', 'error', '-i', raw, '-i', score,
                '-vf', f'fade=t=in:st=0:d=0.8,fade=t=out:st={fade_out:.2f}:d=1.2',
                '-af', 'highpass=f=30,aecho=0.8:0.6:60:0.18,loudnorm=I=-16:TP=-1.5:LRA=11',
                '-c:v', 'libx264', '-preset', 'slow', '-crf', '20', '-pix_fmt', 'yuv420p', '-movflags', '+faststart',
                '-c:a', 'aac', '-b:a', '192k', '-shortest', out], check=True)
print(out)
