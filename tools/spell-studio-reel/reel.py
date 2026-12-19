"""Cut a fixed-step Studio reel into watchable clips with the game's own sounds.

The probe writes one JPEG per simulated frame (24 Hz) plus studio-cues.tsv, a sheet of every
sound the mixer started or stopped keyed by frame number, and a copy of each sound file.
This lays the sounds back under the frames at their frame times, labels each take, adds a
half-speed close-up, and joins the takes into one MP4 with chapters.

  python reel.py <run tag> <frames per take> <shots.json> <output name>
"""
import glob
import json
import os
import re
import shutil
import subprocess
import sys

FPS = 24
# Runs live in scratch/reel/<tag> at the repo root (git-ignored). Films are written to scratch/reel/video.
HERE = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..', 'scratch', 'reel'))


def run_folder(tag):
    if not re.fullmatch(r'[a-zA-Z0-9][a-zA-Z0-9_-]*', tag):
        raise SystemExit('Use a capture tag, not a path.')
    return os.path.join(HERE, tag)


def concat_path(path):
    return path.replace('\\', '/').replace("'", "'\\''")


def find_ffmpeg():
    """MSUI_FFMPEG, then PATH, then the imageio-ffmpeg package (pip install imageio-ffmpeg)."""
    if os.environ.get('MSUI_FFMPEG'):
        return os.environ['MSUI_FFMPEG']
    if shutil.which('ffmpeg'):
        return shutil.which('ffmpeg')
    import imageio_ffmpeg
    return imageio_ffmpeg.get_ffmpeg_exe()


FF = find_ffmpeg()
SERIF = 'C\\:/Windows/Fonts/georgiab.ttf'
SANS = 'C\\:/Windows/Fonts/segoeuib.ttf'
SKIP = ('ambience', 'music')


def run(args):
    done = subprocess.run([FF, '-y', '-v', 'error', '-xerror'] + args, capture_output=True, text=True)
    if done.returncode:
        raise SystemExit('ffmpeg failed:\n' + done.stderr[-3000:])


def cues(folder, first, count):
    """Sounds of one take as (start seconds, length or None, gain, loop, rate, file)."""
    plays, stops = [], {}
    for line in open(os.path.join(folder, 'studio-cues.tsv'), encoding='utf-8'):
        f = line.rstrip('\n').split('\t')
        frame, what, voice = int(f[0]), f[1], f[2]
        if what == 'stop':
            stops.setdefault(voice, frame)
        elif f[3] not in SKIP and float(f[4]) > 0 and first <= frame < first + count:
            plays.append((frame, voice, float(f[4]), f[6] == '1', int(f[7]), f[8]))
    out = []
    for frame, voice, gain, loop, rate, path in plays:
        copy = os.path.join(folder, 'studio-sounds', path.replace('\\', '_').replace('/', '_'))
        if not os.path.exists(copy):
            print('  missing sound', path)
            continue
        end = stops.get(voice)
        length = None if end is None else max(0.02, (min(end, first + count) - frame) / FPS)
        if loop and length is None:
            length = (first + count - frame) / FPS
        out.append(((frame - first) / FPS, length, gain, loop, rate, copy))
    return out


def clip(folder, frames, shot, index, out):
    folder = run_folder(shot['run']) if 'run' in shot else folder
    first = shot['take'] * frames
    count = shot.get('frames', frames)
    if first < 0 or not 0 < count <= frames:
        raise SystemExit('Invalid take or clip length.')
    metadata = os.path.join(folder, 'reel.json')
    if os.path.isfile(metadata):
        with open(metadata, encoding='utf-8-sig') as f:
            meta = json.load(f)
        if frames != meta['frames'] or shot['take'] >= len(meta['takes']):
            raise SystemExit(f'Check the take number and frame count against {metadata}')
        if shot['name'] != meta['takes'][shot['take']]:
            raise SystemExit(f'Take {shot["take"]} is {meta["takes"][shot["take"]]}, got {shot["name"]}')
    names = sorted(glob.glob(os.path.join(folder, 'dumps', 'gameplay-studio-reel-*.jpg')))
    if len(names) < first + count:
        raise SystemExit(f'only {len(names)} frames for take {shot["take"]}')
    listing = out + '.txt'
    with open(listing, 'w', encoding='utf-8') as f:
        for number, name in enumerate(names[first:first + count], first):
            if not os.path.basename(name).startswith(f'gameplay-studio-reel-{number:05d}-'):
                raise SystemExit(f'Missing frame {number} in {folder}')
            f.write(f"file '{concat_path(name)}'\noption framerate {FPS}\n")
    seconds = count / FPS
    ink = shot.get('ink', 'ffd98a')
    title = shot['name'].replace("'", "’")
    label = (f"drawbox=x=24:y=23:w=374:h=84:color=0x09111c@0.86:t=fill,"
             f"drawbox=x=24:y=23:w=4:h=84:color=0x{ink}:t=fill,"
             f"drawtext=fontfile='{SANS}':text='{index + 1:02d}    /    {shot['spec'].upper()}':fontcolor=0x{ink}:fontsize=15:x=44:y=36,"
             f"drawtext=fontfile='{SERIF}':text='{title}':fontcolor=white:fontsize=31:x=43:y=60")
    # The capture is 1920 x 1080. The film is a 1280 x 720 window on it, pixel for pixel.
    wide = (f"[0:v]fps={FPS},crop=1280:720:{shot['crop']},scale=1280:720:in_range=full:out_range=tv,setsar=1,"
            f"{label},format=yuv420p[wide]")
    graph = [wide]
    video = '[wide]'
    total = seconds
    if 'detail' in shot:
        # A second pass of the busiest stretch, twice as close and at half speed, without sound.
        a, b = shot['detail']['frames']
        if not 0 <= a < b <= count:
            raise SystemExit(f'Invalid detail range [{a}, {b}) for {count} frames')
        tag = (f"drawbox=x=1066:y=24:w=190:h=44:color=0x09111c@0.84:t=fill,"
               f"drawtext=fontfile='{SANS}':text='1/2    SPEED':fontcolor=0x{ink}:fontsize=18:x=1105:y=38")
        graph.append(f"[0:v]fps={FPS},trim=start_frame={a}:end_frame={b},setpts=2*(PTS-STARTPTS),fps={FPS},"
                     f"crop={shot['detail'].get('size', '640:360')}:{shot['detail']['crop']},scale=1280:720:flags=lanczos:in_range=full:out_range=tv,setsar=1,"
                     f"{label},{tag},format=yuv420p[close]")
        graph.append('[wide][close]concat=n=2:v=1:a=0[v]')
        video = '[v]'
        total += 2 * (b - a) / FPS
    inputs = ['-f', 'concat', '-safe', '0', '-i', listing]
    mixed = []
    for k, (start, length, gain, loop, rate, path) in enumerate(cues(folder, first, count)):
        if loop:
            inputs += ['-stream_loop', '-1']
        inputs += ['-i', path]
        chain = [f'aresample=44100']
        if rate:
            chain = [f'asetrate={rate}', 'aresample=44100']
        chain.append('aformat=channel_layouts=stereo')
        if length is not None:
            chain += [f'atrim=0:{length:.3f}', f'afade=t=out:st={max(0, length - .04):.3f}:d=0.04']
        chain += [f'volume={gain:.3f}', f'adelay={int(start * 1000)}:all=1']
        graph.append(f'[{k + 1}:a]' + ','.join(chain) + f'[a{k}]')
        mixed.append(f'[a{k}]')
    graph.append(f'anullsrc=r=44100:cl=stereo,atrim=0:{total:.3f}[bed]')
    graph.append('[bed]' + ''.join(mixed) + f'amix=inputs={len(mixed) + 1}:normalize=0:duration=first,'
                 f'alimiter=limit=0.95,atrim=0:{total:.3f}[a]')
    run(inputs + ['-filter_complex', ';'.join(graph), '-map', video, '-map', '[a]', '-r', str(FPS),
                  '-c:v', 'libx264', '-crf', '17', '-preset', 'medium', '-pix_fmt', 'yuv420p',
                  '-c:a', 'aac', '-b:a', '192k', '-ar', '44100', '-t', f'{total:.3f}', '-movflags', '+faststart', out])
    os.remove(listing)
    print(f'  {shot["name"]}: {total:.1f} s, {len(mixed)} sounds')
    return total


def main():
    if len(sys.argv) != 5:
        raise SystemExit('Usage: python reel.py TAG FRAMES SHOTS.json OUTPUT_NAME')
    folder, frames, shots_file, name = run_folder(sys.argv[1]), int(sys.argv[2]), sys.argv[3], sys.argv[4]
    if not re.fullmatch(r"[\w -]+", name):
        raise SystemExit('Use an output name without a path or extension.')
    with open(shots_file, encoding='utf-8-sig') as f:
        shots = json.load(f)
    if not shots:
        raise SystemExit('Supply at least one shot.')
    target = os.path.join(HERE, 'video')
    os.makedirs(target, exist_ok=True)
    parts, meta, at = [], [';FFMETADATA1', f'title=Spell Studio - {name}'], 0.0
    for i, shot in enumerate(shots):
        out = os.path.join(target, f'{name}-{i + 1:02d}.mp4')
        length = clip(folder, frames, shot, i, out)
        parts.append(out)
        meta += ['[CHAPTER]', 'TIMEBASE=1/1000', f'START={int(at * 1000)}', f'END={int((at + length) * 1000)}',
                 f'title={shot["name"]}']
        at += length
    listing = os.path.join(target, 'join.txt')
    open(listing, 'w', encoding='utf-8').write(''.join(f"file '{concat_path(p)}'\n" for p in parts))
    chapters = os.path.join(target, 'join.meta')
    open(chapters, 'w', encoding='utf-8').write('\n'.join(meta) + '\n')
    final = os.path.join(target, name.replace(' ', '-') + '.mp4')
    run(['-f', 'concat', '-safe', '0', '-i', listing, '-f', 'ffmetadata', '-i', chapters, '-map', '0',
         '-map_chapters', '1', '-map_metadata', '1', '-c:v', 'copy', '-c:a', 'aac', '-b:a', '192k',
         '-movflags', '+faststart', final])
    os.remove(listing)
    os.remove(chapters)
    print(final, f'{at:.1f} s')


if __name__ == '__main__':
    main()
