import { writeFileSync } from 'node:fs';

const rate = 44100;
const tau = 2 * Math.PI;
let seed = 7129;
let low = 0;
function noise() {
  seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0;
  return seed / 2147483648 - 1;
}

function hop(t) {
  const shape = Math.sin(Math.PI * Math.min(1, t / 0.095)) ** 2;
  const n = noise();
  low += 0.22 * (n - low);
  return shape * (0.52 * low + 0.055 * n +
    0.10 * Math.sin(tau * (340 * t + 2700 * t * t)));
}

function impact(t) {
  const n = noise();
  low += 0.29 * (n - low);
  const attack = Math.min(1, t / 0.002);
  const thump = Math.sin(tau * (108 * t + 50 * (1 - Math.exp(-22 * t)) / 22));
  const tap = Math.sin(tau * (690 * t + 330 * (1 - Math.exp(-35 * t)) / 35));
  return attack * (0.61 * thump * Math.exp(-t / 0.026)
    + (0.42 * low + 0.14 * n + 0.13 * tap) * Math.exp(-t / 0.013));
}

function step(t) {
  const n = noise();
  low += 0.16 * (n - low);
  const attack = Math.min(1, t / 0.003);
  const body = Math.sin(tau * (170 * t + 60 * (1 - Math.exp(-30 * t)) / 30));
  return attack * (0.30 * body * Math.exp(-t / 0.022)
    + (0.16 * low + 0.04 * n) * Math.exp(-t / 0.011));
}

// Bright band path: one-pole low pass subtracted from the source keeps 4-8 kHz transients,
// which is the part the ear reads as "crisp" instead of the dull foley body below 3 kHz.
let hi = 0;
function bright(n) {
  hi += 0.55 * (n - hi);
  return n - hi;
}

function thrustRise(t) {
  const attack = Math.min(1, t / 0.004);
  const b = bright(noise());
  const chirp = Math.sin(tau * (900 * t + 4200 * t * t));
  return attack * (0.55 * b * Math.exp(-t / 0.045) + 0.22 * chirp * Math.exp(-t / 0.030));
}

// Broadband slices for the two light stabs. No sine on top of the body: a pitched whistle read as a
// bird chirp, while raw noise split into three overlapping bands reads as "欻" — cloth and air cut.
let air = 0;
let air2 = 0;
function thrustHit(t) {
  const attack = Math.min(1, t / 0.005);
  const n = noise();
  const b = bright(noise());
  air += 0.06 * (n - air);
  air2 += 0.23 * (n - air2);
  const cut = n - air;        // above ~420 Hz: the slice itself
  const shell = air2 - air;   // 420-1600 Hz: the weight behind it
  return 1.24 * attack * (0.60 * cut * Math.exp(-t / 0.020)
    + 0.28 * shell * Math.exp(-t / 0.015)
    + 0.26 * b * Math.exp(-t / 0.009)
    + 0.12 * air * Math.exp(-t / 0.028));
}

// Landing: keep the plain attack's "咚" skeleton but sink it. 86 Hz body with a long decay, a 46 Hz
// sub tail for the shake, and just enough mid noise that it still cracks instead of thudding dull.
function thrustFinisher(t) {
  const n = noise();
  low += 0.30 * (n - low);
  const b = bright(noise());
  air += 0.06 * (n - air);
  const attack = Math.min(1, t / 0.002);
  const thump = Math.sin(tau * (86 * t + 44 * (1 - Math.exp(-20 * t)) / 20));
  const sub = Math.sin(tau * (46 * t + 6 * (1 - Math.exp(-8 * t)) / 8));
  const rumble = Math.sin(tau * (58 * t + 9 * (1 - Math.exp(-9 * t)) / 9));
  const tap = Math.sin(tau * (620 * t + 300 * (1 - Math.exp(-35 * t)) / 35));
  const mid = Math.sin(tau * (210 * t + 40 * (1 - Math.exp(-24 * t)) / 24));
  return 0.72 * attack * (0.60 * thump * Math.exp(-t / 0.050)
    + 0.32 * sub * Math.exp(-t / 0.115)
    + 0.22 * mid * Math.exp(-t / 0.034)
    + (0.32 * low + 0.10 * n + 0.10 * tap) * Math.exp(-t / 0.016)
    + 0.15 * rumble * Math.exp(-t / 0.090)
    + 0.10 * b * Math.exp(-t / 0.005)
    + 0.13 * (n - air) * Math.exp(-t / 0.012));
}

function writeClip(name, seconds, render) {
  const samples = Math.round(rate * seconds);
  const wav = Buffer.alloc(44 + samples * 2);
  wav.write('RIFF', 0);
  wav.writeUInt32LE(wav.length - 8, 4);
  wav.write('WAVEfmt ', 8);
  wav.writeUInt32LE(16, 16);
  wav.writeUInt16LE(1, 20);
  wav.writeUInt16LE(1, 22);
  wav.writeUInt32LE(rate, 24);
  wav.writeUInt32LE(rate * 2, 28);
  wav.writeUInt16LE(2, 32);
  wav.writeUInt16LE(16, 34);
  wav.write('data', 36);
  wav.writeUInt32LE(samples * 2, 40);
  for (let i = 0; i < samples; i++) {
    const value = render(i / rate) * Math.min(1, (samples - 1 - i) / (rate * 0.012));
    wav.writeInt16LE(Math.round(Math.max(-1, Math.min(1, value)) * 32767), 44 + i * 2);
  }
  writeFileSync(new URL(`../unity/HomelessPetHelper/Assets/Art/Audio/Siege/${name}.wav`, import.meta.url), wav);
}

writeClip('fish-hop', 0.10, hop);
writeClip('fish-impact', 0.18, impact);
// One soft landing per visible hop; the dispatcher fires it every SiegeSoundProfiles.HopStride.
writeClip('fish-step', 0.08, step);
// 咸鱼突刺：起手一记上挑气切，两段轻刺，第三段落地重击。
writeClip('fish-thrust-rise', 0.10, thrustRise);
writeClip('fish-thrust-hit', 0.075, thrustHit);
writeClip('fish-thrust-finisher', 0.26, thrustFinisher);
