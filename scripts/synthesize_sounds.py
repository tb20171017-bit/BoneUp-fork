"""Offline BoneUp Foley and musical cues. Python 3 with NumPy and SciPy.
Run on a developer machine with FFmpeg and ffprobe on PATH. Use a staging
directory so that a failed encode never writes into the installed application.
"""
import argparse
import shutil
from pathlib import Path
import subprocess
import numpy as np
from scipy import signal
from scipy.interpolate import PchipInterpolator
from scipy.io import wavfile

SR = 44100
rng = np.random.default_rng(132615)
pi = np.pi
sounds = {}


def clock(seconds):
    return np.arange(round(seconds * SR)) / SR


def ramp(x):
    return .5 - .5 * np.cos(pi * np.clip(x, 0, 1))


def osc(freq):
    return np.sin(2 * pi / SR * np.cumsum(freq))


def air(t, low, high):
    sos = signal.butter(2, (low, high), btype="band", fs=SR, output="sos")
    y = signal.sosfilt(sos, rng.normal(size=len(t)))
    return y / np.std(y)


def mix(*layers):
    parts = [(round(start * SR), sound, gain) for start, sound, gain in layers]
    out = np.zeros(max(i + len(y) for i, y, _ in parts))
    for i, y, gain in parts:
        out[i:i+len(y)] += gain * y
    return out


def tine(hz, life=.38, material='glass'):
    # Slightly inharmonic modes. Short upper modes and the mallet transient
    # carry the attack while the fundamental rings out.
    modes = {
        'glass': [(1, 1, 1), (2.016, .26, .64), (2.74, .17, .37), (4.13, .07, .23)],
        'wood': [(1, 1, .8), (2.78, .38, .32), (4.96, .13, .25)],
        'felt': [(1, 1, 1.15), (2.001, .22, .72), (3, .065, .43)],
        'silver': [(1, 1, 1), (1.006, .34, 1), (2.42, .18, .45), (3.89, .11, .25)]
    }
    t = clock(life)
    a = .014 if material == 'felt' else .0025
    y = np.zeros_like(t)
    for factor, amp, sustain in modes[material]:
        f = hz * factor * (1 + .012 * np.exp(-t/.008))
        y += amp * osc(f) * np.exp(-5.4*t/(life*sustain))
    y += (.014 if material == 'felt' else .085)*air(t, 1800, 7600)*np.exp(-t/.006)
    return y * ramp(t/a) * ramp((life-t)/.015)


def pip(start, end, life):
    t = clock(life)
    f = end + (start-end)*np.exp(-5*t/life)
    return (osc(f) + .19*osc(f*2.01))*ramp(t/.003)*np.exp(-4*t/life)*ramp((life-t)/.015)


def brush(life, low=1150, high=5500):
    t = clock(life)
    return air(t, low, high) * np.sin(pi*t/life)**1.6 * (.5+.5*t/life)


def notes(seq, life=.48, material='glass'):
    return mix(*[(time, tine(440*2**((key-69)/12), life, material), gain)
                 for time, key, gain in seq])


def mew(pitches, length, size=1, trill=0):
    # A voiced m-ee-aa-ow with moving resonances. The short nasal onset and
    # the closing glide have a different spectrum from the open vowel.
    t = clock(length)
    u = t/length
    def curve(points):
        return PchipInterpolator(np.linspace(0, 1, len(points)), points)(u)
    onset = min(.22, .055 / length)
    f = PchipInterpolator(np.linspace(0, 1, len(pitches)), pitches)(
        np.clip((u-onset)/(1-onset),0,1))
    f *= (.72 + .28*ramp(u/(onset+.07)) - .17*ramp((u-.82)/.18))
    f *= 1+.015*np.sin(t*2*pi*8.3)+.006*np.sin(t*2*pi*19.3)+.014*air(t,9,55)
    phase = 2*pi*np.cumsum(f)/SR
    f1 = curve([370,420,730,1130,1250,840,560,365])*size
    f2 = curve([1480,2220,2490,2260,1640,1190,980,850])*size
    vowel = ramp((u-onset*.7)/.18)*ramp((1-u)/.32)
    voice = np.zeros_like(t)
    for k in range(1, 19):
        high = np.exp(-.5*((k*f-3570*size)/440)**2)
        middle = np.exp(-.5*((k*f-f2)/260)**2)
        low = np.exp(-.5*((k*f-f1)/217)**2)
        amp = (.61/k**1.75 + (.86*low+.66*middle+.29*high)*vowel/k**.43)
        voice += amp * np.sin(k*phase + .22*k)
    voice *= 1+(.055+trill+.17*(1-vowel))*np.sin(2*pi*26*t)
    voice += .042*air(t, 1000, 5600)*(.46+u)
    env = curve([.24,.67,1,.96,.92,.82,.63,.22])
    return np.tanh(voice*1.32)*env*ramp(u/.09)*ramp((1-u)/.17)


def cue(name, sound, db=-23, room=.095):
    # Design to the loudest 80 ms, not the file length. Leave headroom for
    # adjacent actions. Reflections are baked in, no DSP runs in the app.
    x = mix((0,sound,1),(.027,sound,room),(.049,sound,room*.63),(.083,sound,room*.35))
    x = signal.sosfilt(signal.butter(2, 156, 'highpass', fs=SR, output='sos'), x)
    n = min(round(.080*SR), len(x))
    p = np.cumsum(np.r_[0,x*x])
    loud = np.sqrt(np.max(p[n:]-p[:-n])/n)
    x *= min(10**(db/20)/loud,.495/np.max(np.abs(x)))
    stop = np.where(abs(x)>.00011)[0][-1]+round(.014*SR)
    x = x[:stop]
    x *= ramp(clock(len(x)/SR)/.001) * ramp(clock(len(x)/SR)[::-1]/.012)
    assert name not in sounds and np.isfinite(x).all()
    sounds[name] = x


# Three-note rising signature for UP. A quiet high answer follows the stretch.
cue('cat_revive', mix((0,pip(480,885,.122),.47),
    (.018,notes([(0,74,.78),(.094,78,.86),(.207,81,1)],.59),1),
    (.245,brush(.23,2600,6890),.026),
    (.348,notes([(0,86,.42),(.086,90,.21)],.49,'silver'),1)), -19.5, .145)
cue('cat_blip',mix((0,pip(840,1280,.094),1),(.025,tine(1661,.109,'wood'),.32)),-25)
cue('lamp_click',mix((0,tine(1397,.055,'wood'),1),(.025,tine(1976,.077,'wood'),.63)),-26)
cue('bump_floor',mix((0,pip(1550,950,.086),.83),(.013,tine(1880,.121),.48)),-25)
cue('bump_glass',notes([(0,88,1),(.035,95,.46)],.221,'silver'),-25)
cue('rattle',notes([(0,81,1),(.135,78,.71)],.4,'glass'),-22)
cue('cat_toll',mix((0,notes([(0,74,1),(.185,81,.91),(.45,83,.75)],.64),1),
                   (.185,tine(587.33,.68,'felt'),.38)),-19.8)
cue('chime',mix((0,notes([(0,78,1),(.115,81,.95),(.36,86,.69)],.57,'wood'),1),
                (.345,tine(1174.66,.71),.45)),-21)
cue('sleep',notes([(0,81,.74),(.27,78,.84),(.57,74,.69),(.615,69,.41)],1.02,'felt'),-23.5,.15)
cue('wake',mix((0,notes([(0,74,1),(.147,78,.79),(.276,81,.85),(.592,83,.79),(.8,86,.71)],.56),1),
               (.8,tine(740,.77,'felt'),.56)),-18.7,.13)
cue('fanfare',mix((0,notes([(0,74,.8),(.14,78,.72),(.275,81,1),(.49,83,.76),(.68,81,.84)],.53),1),
                   (.65,notes([(0,74,.58),(.08,78,.55),(.15,86,.36)],.84,'felt'),1)),-20.3,.12)
cue('overtime',notes([(0,78,1),(.18,74,.74)],.54,'felt'),-23)
cue('phone_ring',notes([(0,83,.91),(.091,86,.78),(.34,83,.8),(.438,86,.66)],.35,'silver'),-22)
cue('cat_sigh',mix((0,mew([705,799,663,510,450],.37),.65),(.09,brush(.31,900,3200),.049)),-24)
cue('cat_groan',mew([665,890,765,625,537],.39,1.08,.065),-23)
cue('cat_groan_deep',mew([438,590,630,510,435,351],.51,.91,.13),-23)
cue('cat_crumble',mix(*[(i*.043,tine(hz,.11,'wood'),.94**i)
                        for i,hz in enumerate([1510,1130,1860,1320,1920,980])]),-24)

# The six approved vocal samples are field recordings. Keep them byte-for-byte.
CAT_VOICES = ('voice_meow', 'reply_scar', 'voice_meow_hi', 'reply_dango',
              'voice_curly', 'reply_curly')

# Compatibility sounds for the older animal and action IDs.
for key, base, shape, dur, trill in [
    ('bark',515,[1,1.52,.95,.77],.17,.1),
    ('croc',423,[1,1.15,1.3,.8],.28,.29),
    ('fox',698,[1,1.14,1.39,.93,1.1],.32,.03),
    ('giraffe',543,[1,1.12,1.18,1.53],.43,.04),
    ('howl',497,[1,1.3,1.64,1.37,1.27],.62,.05),
    ('husky',532,[1,1.31,.88,1.13,.78],.42,.15),
    ('panda',452,[1,1.31,1.06],.27,.14),
    ('rabbit',849,[1,1.31,1.18,.9],.142,.02),
    ('roar',403,[1,1.62,1.28,.98],.4,.23),
    ('shark',660,[1,1.1,.83,1.13],.24,.22),
    ('tiger',430,[1,1.38,1.43,1.11,.85],.38,.19),
    ('trumpet',597,[1,1.49,1.58,1.41],.44,.11)
]:
    cue('voice_'+key,mew(np.array(shape)*base,dur,.83+base/2600,trill),-23)

cue('act_bamboo',mix(*[(i*.156,tine(f,.16,'wood'),g)
                       for i,(f,g) in enumerate([(1180,1),(1572,.58),(975,.79),(1465,.55)])]),-24)
cue('act_chomp',mix((0,pip(1562,699,.083),1),(.058,tine(1930,.13,'wood'),.55),(.038,brush(.06),.21)),-23)
cue('act_glass_crack',notes([(0,86,.75),(.023,90,.82),(.076,93,.42),(.149,98,.28)],.255,'silver'),-24)
cue('act_hiss',mix((0,mew([740,852,566,415],.253,1.04,.19),1),(.04,brush(.238),.15)),-23.4)
cue('act_howl',mew([435,595,755,863,775,703,539],.78,1,.075),-23)
cue('act_roar_lion',mew([391,521,659,620,472,389],.566,.94,.28),-23)
cue('act_roar_tiger',mew([480,635,714,530,496,410],.457,.96,.24),-23)
cue('act_scratch',mix(*[(i*.059,mix((0,brush(.06),.17),(.011,tine(f,.08,'wood'),1)),1)
                        for i,f in enumerate([1250,1480,1790])]),-24)
cue('act_slash',mix((0,brush(.17),.13),(.018,pip(680,2130,.19),.57)),-24)
cue('act_neck',mix((0,pip(475,765,.21),.47),(.122,pip(710,1200,.247),1)),-23)
cue('act_shockwave',mix((0,brush(.26),.11),(.012,pip(1120,676,.265),1),
                        (.09,notes([(0,81,.58),(.06,86,.45)],.458,'silver'),1)),-23)
cue('act_slap',mix((0,brush(.067,1600,6800),.29),(.003,tine(1421,.087,'wood'),1)),-24.6)
cue('act_love',mix((0,pip(648,964,.117),.52),(.052,notes([(0,83,.9),(.145,86,.71),(.21,90,.36)],.51),1)),-22)
cue('act_dance',notes([(0,74,1),(.19,78,.88),(.31,81,.7),(.53,83,.78),(.76,78,.9),
                       (.93,81,.73),(1.23,86,.67)],.33,'wood'),-22.3)
cue('act_moonwalk',mix((0,notes([(0,83,.7),(.17,81,1),(.42,78,.8),(.69,74,.82)],.26,'wood'),1),
                       (.75,pip(593,1207,.266),.68)),-22.5)


def build(src, dst):
    dst.mkdir(parents=True, exist_ok=True)
    for name in CAT_VOICES:
        shutil.copyfile(src/(name+'.wav'), dst/(name+'.wav'))
    for name, data in sounds.items():
        wavfile.write(dst/(name+'.wav'),SR,np.rint(data*32767).astype('<i2'))
    # Keep every original video packet. The sound finishes before optional speech.
    for movie, name in [('stand','cat_toll'),('lunch','chime'),('sleep','sleep'),
                        ('wake','wake'),('offWork','fanfare')]:
        video = src/(movie+'.mp4')
        duration = subprocess.check_output(['ffprobe','-v','error','-select_streams','v:0',
            '-show_entries','stream=duration','-of','csv=p=0',str(video)],text=True).strip()
        subprocess.run(['ffmpeg','-nostdin','-v','error','-y','-i',str(video),
            '-i',str(dst/(name+'.wav')),'-map','0:v:0','-map','1:a:0','-c:v','copy',
            '-c:a','aac','-b:a','128k','-af','apad,atrim=end='+duration,
            '-movflags','+faststart',str(dst/video.name)],check=True)
    print(f'Generated {len(sounds)} WAVs, preserved {len(CAT_VOICES)} voices and 5 audio tracks in {dst}')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('destination',type=Path)
    parser.add_argument('--source',type=Path,default=Path('assets'))
    args = parser.parse_args()
    if args.destination.resolve() == args.source.resolve():
        parser.error('Choose a separate staging directory.')
    build(args.source, args.destination)
