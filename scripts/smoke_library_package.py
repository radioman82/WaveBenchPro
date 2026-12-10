"""Exercise actual packaged EXEs with isolated settings, no device or desktop control."""
import argparse
import hashlib
import json
import math
import os
import pathlib
import struct
import wave
from drum_pilot import Client, atomic

p = argparse.ArgumentParser()
p.add_argument('--package', required=True, type=pathlib.Path)
p.add_argument('--output', required=True, type=pathlib.Path)
p.add_argument('--projects', required=True, type=pathlib.Path)
p.add_argument('--reference-wav', type=pathlib.Path)
a = p.parse_args()
a.output.mkdir(parents=True, exist_ok=True)
a.projects.mkdir(parents=True, exist_ok=True)
local, sync = a.output/'local', a.output/'sync'
local.mkdir(exist_ok=True)
sync.mkdir(exist_ok=True)
source = local/'synthetic.wav'
with wave.open(str(source), 'wb') as stream:
    stream.setnchannels(1)
    stream.setsampwidth(2)
    stream.setframerate(48000)
    stream.writeframes(b''.join(struct.pack('<h', int(5000*math.sin(i*.05))) for i in range(12000)))
digest = hashlib.sha256(source.read_bytes()).hexdigest()
settings = a.output/'isolated-settings.json'
atomic(settings, dict(SampleLibrary=dict(Enabled=True, LocalPath=str(local), SyncPath=str(sync),
                                       CachePath=str(a.output/'cache'), Destination=2, CacheLimitMb=32)))
env = dict(os.environ, WAVEBENCH_SETTINGS_PATH=str(settings))
results = []
for name in ['WaveBenchPro.exe', 'WaveBench.Mcp.exe']:
    client = Client(a.package/name, a.output, ['--mcp', '--headless'] if name == 'WaveBenchPro.exe' else [], env)
    try:
        init = client.rpc('initialize', dict(protocolVersion='2024-11-05', capabilities={}, clientInfo=dict(name='PackageSmoke', version='1')))
        tools = client.rpc('tools/list', {})['tools']
        assert len(tools) == 33
        assert not any(t['name']=='delete_library' for t in tools)
        status = client.tool('get_library_status')
        assert status['enabled']
        stored = client.tool('save_library_sample', root='local', relative_path='synthetic.wav', category='kick', style='test', license='synthetic test signal')
        sid = stored['sample']['id']
        assert sid == digest
        assert [x['status'] for x in stored['targets']] == ['saved_local','provided_for_sync_unconfirmed']
        atomic(local/'DrumKits/synthetic-test.json', dict(id='synthetic-test', roles=dict(kick=sid)))
        assert client.tool('get_library_kit', id='synthetic-test')['kits']
        found = client.tool('search_library', category='kick', style='test')['samples']
        assert len(found) == 2
        # This is explicitly synthetic test feedback, not a real operator judgment about a plugin sound.
        feedback = client.tool('update_library_metadata', id=sid, rating=1, comment='automated synthetic persistence test fixture', operator_confirmed=True, style='test')
        assert feedback['targets'][1]['status'] == 'provided_for_sync_unconfirmed'
        assert pathlib.Path(feedback['targets'][1]['path']).exists()
        client.tool('create_project', name='Library package smoke', sample_rate=48000, bpm=120)
        client.tool('add_track', name='Synthetic sample')
        client.tool('load_library_sample', id=sid, insert_into_project=True, track_index=0, start_bar=1)
        project = a.projects/('Bibliothek-Abnahme-20261210-'+name.replace('.exe','')+'.wbproj')
        saved = client.tool('save_project', file_path=str(project), portable=True)
        client.tool('open_project', path=str(project))
        summary = client.tool('get_project_summary')
        assert len(summary['tracks']) == 1 and len(summary['tracks'][0]['clips']) == 1
        mix = a.projects/('Bibliothek-Abnahme-20261210-'+name.replace('.exe','')+'.wav')
        client.tool('render_mixdown', output_path=str(mix))
        assert mix.exists() and mix.stat().st_size > 44
        reference_result = None
        if a.reference_wav:
            original_hash = hashlib.sha256(a.reference_wav.read_bytes()).hexdigest()
            client.tool('create_project', name='Bedienlogik reference', sample_rate=48000, bpm=120)
            for index in range(2):
                track = client.tool('add_track', name='Reference '+str(index+1))
                client.tool('add_clip', track_id=track['track_id'], audio_path=str(a.reference_wav), start_bar=1, auto_bpm_sync=False)
            reference_project = a.projects/('Bedienlogik-Abnahme-20261210-'+name.replace('.exe','')+'.wbproj')
            client.tool('save_project', file_path=str(reference_project), portable=True)
            client.tool('open_project', path=str(reference_project))
            reference_result = client.tool('get_project_summary')
            assert len(reference_result['tracks']) == 2
            assert hashlib.sha256(a.reference_wav.read_bytes()).hexdigest() == original_hash
        results.append(dict(exe=name, sha256=hashlib.sha256((a.package/name).read_bytes()).hexdigest(), tools=len(tools),
                            init=init, status=status, stored=stored, feedback=feedback, reopened=summary, project=str(project), mix=str(mix),
                            reference_reopened=reference_result))
    finally:
        client.close()
    # A new process must see the stored metadata and feedback without rendering again.
    client = Client(a.package/name, a.output, ['--mcp','--headless'] if name=='WaveBenchPro.exe' else [], env)
    try:
        assert client.tool('search_library', category='kick')['samples'][0]['feedback']
    finally:
        client.close()
atomic(a.output/'package-smoke.json', results)
print('Both packaged EXEs: handshake, 33 tools, dual save/hash, kit lookup, sample insertion, portable save/reopen, mixdown and process restart passed.')
