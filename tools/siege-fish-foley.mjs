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
