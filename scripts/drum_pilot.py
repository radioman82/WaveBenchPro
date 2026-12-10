"""Bounded offline MCP pilot. No desktop control, credentials or provider changes.

Usage: python scripts/drum_pilot.py --exe PATH --output PATH [--render]
Repeat calls resume hash-verified completed probes; all source recordings stay private.
"""
import argparse
import hashlib
import json
import pathlib
import queue
import subprocess
import threading
import time


def atomic(path, value):
    path.parent.mkdir(parents=True, exist_ok=True)
    tmp = path.with_suffix(path.suffix + '.tmp')
    tmp.write_text(json.dumps(value, ensure_ascii=False, indent=2), encoding='utf-8')
    tmp.replace(path)


class Client:
    def __init__(self, exe, output, extra_args=(), env=None):
        self.log = (output / 'mcp-stderr.log').open('a', encoding='utf-8')
        self.proc = subprocess.Popen([str(exe), *extra_args], stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                                     stderr=self.log, text=True, encoding='utf-8', creationflags=0x08000000, env=env)
        self.q = queue.Queue()
        self.seq = 0
        def reader():
            for line in self.proc.stdout:
                try:
                    self.q.put(json.loads(line))
                except ValueError:
                    pass
        threading.Thread(target=reader, daemon=True).start()

    def rpc(self, method, params, timeout=160):
        self.seq += 1
        self.proc.stdin.write(json.dumps(dict(jsonrpc='2.0', id=self.seq, method=method, params=params)) + '\n')
        self.proc.stdin.flush()
        end = time.monotonic() + timeout
        while time.monotonic() < end:
            result = self.q.get(timeout=max(.1, end-time.monotonic()))
            if result.get('id') == self.seq:
                if 'error' in result:
                    raise RuntimeError(result['error'])
                return result['result']
        raise TimeoutError(method)

    def tool(self, tool_name, **args):
        value = self.rpc('tools/call', dict(name=tool_name, arguments=args))
        if value.get('isError'):
            raise RuntimeError(value)
        raw = value['content'][0]['text']
        try:
            return json.loads(raw)
        except ValueError:
            return dict(message=raw)

    def close(self):
        self.proc.stdin.close()
        try:
            self.proc.wait(timeout=10)
        except subprocess.TimeoutExpired:
            self.proc.kill()
        self.log.close()


def main():
    p = argparse.ArgumentParser()
    p.add_argument('--exe', type=pathlib.Path, required=True)
    p.add_argument('--output', type=pathlib.Path, required=True)
    p.add_argument('--render', action='store_true')
    a = p.parse_args()
    a.output.mkdir(parents=True, exist_ok=True)
    c = Client(a.exe, a.output)
    try:
        atomic(a.output/'handshake.json', c.rpc('initialize', dict(protocolVersion='2024-11-05', capabilities={}, clientInfo=dict(name='WaveBenchDrumPilot', version='1'))))
        atomic(a.output/'tools.json', c.rpc('tools/list', {}))
        inventory = c.tool('list_instruments')
        atomic(a.output/'inventory.json', inventory)
        # Two instruments, two presets at most, three notes and three velocities each.
        for name in ['CMI V', 'BucketPops', 'HALion Sonic']:
            path = a.output/(name.replace(' ', '_')+'-details.json')
            if not path.exists():
                try:
                    atomic(path, c.tool('get_instrument_details', instrument_name=name, max_parameters=8))
                except Exception as e:
                    atomic(path, dict(error=str(e)))
        if not a.render:
            return
        c.tool('create_project', name='Drumklanganalyse Pilot', bpm=120, sample_rate=48000)
        cache = json.loads((pathlib.Path.home()/'AppData/Local/WaveBenchPro/vst3-instruments-cache.json').read_text(encoding='utf-8-sig'))
        for name in ['CMI V', 'BucketPops']:
            details = json.loads((a.output/(name.replace(' ', '_')+'-details.json')).read_text(encoding='utf-8'))
            audition = a.output/(name.replace(' ', '_')+'-audition.json')
            if not audition.exists():
                atomic(audition, c.tool('audition_instrument_presets', instrument_name=name, max_programs=2, include_vstpresets=True))
            descriptor = next(i for i in cache if i['Name'] == name)
            for note in [36, 38, 42]:
                for velocity in [64, 100, 127]:
                    identity = dict(plugin_id=descriptor['ClassId'], plugin_version=descriptor['Version'],
                                    preset_index=0, preset_name=next((x['name'] for group in details.get('program_lists', [])
                                        for x in group.get('programs', []) if x['index'] == 0), 'unknown'), note=note, velocity=velocity,
                                    channel=1, sample_rate=48000, duration_beats=.2)
                    sid = hashlib.sha256(json.dumps(identity, sort_keys=True).encode()).hexdigest()[:32]
                    wav = a.output/'Samples'/(sid+'.wav')
                    meta = a.output/'InstrumentCatalog'/(sid+'.json')
                    if meta.exists() and wav.exists():
                        old = json.loads(meta.read_text(encoding='utf-8'))
                        if old.get('sha256') == hashlib.sha256(wav.read_bytes()).hexdigest():
                            continue
                    wav.parent.mkdir(parents=True, exist_ok=True)
                    try:
                        render = c.tool('render_instrument_clip', instrument_name=name, program_index=0,
                                        notes=[dict(pitch=note, velocity=velocity/127, start_beat=0, duration_beats=.2)],
                                        output_wav_path=str(wav), insert_into_project=False)
                        metrics = c.tool('analyze_audio', target='file', path=str(wav))
                        atomic(meta, dict(id=sid, source=identity, instrument=name, render=render,
                                          relative_path=str(wav.relative_to(a.output)), sha256=hashlib.sha256(wav.read_bytes()).hexdigest(),
                                          metrics=metrics, category='unclear', confidence=0, review_status='listening_required',
                                          style_tags=[], license='unknown - private evaluation only', processing='none; original render retained'))
                    except Exception as e:
                        atomic(a.output/'AnalysisLogs'/(sid+'.json'), dict(source=identity, error=str(e)))
            print('Completed bounded group: '+name, flush=True)
    finally:
        c.close()


if __name__ == '__main__':
    main()
