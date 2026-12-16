'use strict';
// Narration. On Windows this uses the voices built into Windows (System.Speech / SAPI), so
// nothing has to be installed. Elsewhere it uses espeak-ng if present (handy for development),
// otherwise silence of the estimated length.

const { execFile } = require('child_process');
const fs = require('fs');
const os = require('os');
const path = require('path');

const isWin = process.platform === 'win32';

function run(cmd, args, opts = {}) {
  return new Promise((resolve, reject) => {
    execFile(cmd, args, { windowsHide: true, maxBuffer: 32 * 1024 * 1024, ...opts }, (err, stdout, stderr) => {
      if (err) { err.message += '\n' + (stderr || ''); reject(err); } else resolve(stdout);
    });
  });
}

async function runPowerShell(script, args = []) {
  const file = path.join(os.tmpdir(), `clipcraft-${process.pid}-${Date.now()}-${Math.random().toString(36).slice(2)}.ps1`);
  // BOM so Windows PowerShell 5.1 reads the script as UTF-8
  fs.writeFileSync(file, '﻿' + script, 'utf8');
  try {
    return await run('powershell.exe', ['-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-File', file, ...args], { timeout: 10 * 60 * 1000 });
  } finally {
    fs.rm(file, { force: true }, () => {});
  }
}

const LIST_VOICES_PS = `
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
Add-Type -AssemblyName System.Speech
$s = New-Object System.Speech.Synthesis.SpeechSynthesizer
$list = @()
foreach ($v in $s.GetInstalledVoices()) {
  if ($v.Enabled) { $list += [pscustomobject]@{ name = $v.VoiceInfo.Name; gender = "$($v.VoiceInfo.Gender)"; culture = "$($v.VoiceInfo.Culture)" } }
}
ConvertTo-Json -InputObject @($list) -Compress
`;

const SPEAK_PS = `
param([string]$jobsPath)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Speech
$jobs = Get-Content -Raw -Encoding UTF8 -Path $jobsPath | ConvertFrom-Json
$s = New-Object System.Speech.Synthesis.SpeechSynthesizer
if ($jobs.voice) { try { $s.SelectVoice($jobs.voice) } catch { } }
$s.Rate = [int]$jobs.rate
$s.Volume = 100
$fmt = New-Object System.Speech.AudioFormat.SpeechAudioFormatInfo(22050, [System.Speech.AudioFormat.AudioBitsPerSample]::Sixteen, [System.Speech.AudioFormat.AudioChannel]::Mono)
foreach ($j in $jobs.items) {
  $s.SetOutputToWaveFile($j.out, $fmt)
  $pb = New-Object System.Speech.Synthesis.PromptBuilder
  $style = New-Object System.Speech.Synthesis.PromptStyle
  $style.Emphasis = [System.Speech.Synthesis.PromptEmphasis]::Moderate
  $pb.StartStyle($style)
  $pb.AppendText($j.text)
  $pb.EndStyle()
  $s.Speak($pb)
  $s.SetOutputToNull()
}
$s.Dispose()
'ok'
`;

let espeak = null;
async function findEspeak() {
  if (espeak !== null) return espeak;
  for (const c of ['espeak-ng', 'espeak']) {
    try { await run(c, ['--version']); espeak = c; return c; } catch { /* not installed */ }
  }
  espeak = '';
  return '';
}

async function listVoices() {
  if (isWin) {
    try {
      const out = await runPowerShell(LIST_VOICES_PS);
      const list = JSON.parse(out.trim() || '[]');
      return (Array.isArray(list) ? list : [list]).filter(Boolean);
    } catch (e) {
      return [];
    }
  }
  if (await findEspeak()) return [{ name: 'espeak (en-us)', gender: 'Male', culture: 'en-US' }];
  return [];
}

// items: [{text, out}] -> writes a WAV for each. Returns true if real speech was produced.
async function synthesize(items, { voice = '', rate = 0 } = {}) {
  if (!items.length) return true;
  if (isWin) {
    const jobsPath = path.join(os.tmpdir(), `clipcraft-jobs-${process.pid}-${Date.now()}.json`);
    fs.writeFileSync(jobsPath, JSON.stringify({ voice, rate: Math.max(-10, Math.min(10, Math.round(rate))), items }), 'utf8');
    try {
      await runPowerShell(SPEAK_PS, [jobsPath]);
      return true;
    } finally {
      fs.rm(jobsPath, { force: true }, () => {});
    }
  }
  const es = await findEspeak();
  if (es) {
    for (const it of items) await run(es, ['-v', 'en-us', '-s', String(Math.round(165 * Math.pow(1.1, rate))), '-w', it.out, it.text]);
    return true;
  }
  return false;
}

module.exports = { listVoices, synthesize, runPowerShell };
