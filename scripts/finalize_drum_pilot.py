"""Summarize measured pilot data, preserve raw probes and create explicitly incomplete style kits."""
import argparse
import csv
import hashlib
import json
import pathlib
from datetime import datetime, timezone
from drum_pilot import atomic

p = argparse.ArgumentParser()
p.add_argument('output', type=pathlib.Path)
a = p.parse_args()
entries = []
seen = {}
for path in sorted((a.output/'InstrumentCatalog').glob('*.json')):
    d = json.loads(path.read_text(encoding='utf-8'))
    metrics = d['metrics']
    silent = metrics['peakLinear'] < 1e-6
    # Technical silence is objective. Fine drum categories require listening or stronger evidence.
    d['category'] = 'silent' if silent else 'unclear'
    d['confidence'] = 1 if silent else 0
    d['review_status'] = 'technically_silent' if silent else 'listening_required'
    d['duplicate_of'] = seen.get(d['sha256'])
    seen.setdefault(d['sha256'], d['id'])
    d['created_utc'] = datetime.fromtimestamp(path.stat().st_mtime, timezone.utc).isoformat()
    d['attack_ms'] = None
    d['decay_ms'] = None
    d['preset_state_verified'] = False
    atomic(path, d)
    entries.append(d)
    # Canonical library catalog uses content identity and keeps source/probe provenance.
    meta = dict(id=d['sha256'], relativePath=d['relative_path'], sha256=d['sha256'],
                sampleRate=metrics['sampleRate'], channels=metrics['channels'], durationSeconds=metrics['durationSeconds'],
                category=d['category'], styles=d['style_tags'], bpm=None, key=None,
                origin=d['instrument'], license=d['license'], source=d['source'], analysis=metrics, schemaVersion=1)
    destination = a.output/'Knowledge/InstrumentCatalog'/(d['sha256']+'.json')
    if not destination.exists():
        atomic(destination, meta)
roles = ['kick', 'snare', 'clap', 'closed-hat', 'open-hat', 'tom', 'percussion']
styles = [('italo-disco', 110, 125), ('schlager-discofox', 115, 135), ('synthpop', 95, 125),
          ('synthwave', 80, 115), ('house', 118, 130), ('techno', 125, 145)]
for style, low, high in styles:
    kit = dict(id='pilot-'+style, style=style, status='incomplete_unreviewed', roles={role: None for role in roles},
               missing_roles=roles, candidate_ids=sorted({d['sha256'] for d in entries if d['category'] != 'silent'}),
               alternatives=[], gain=1, pan=0, velocity_recommendation=None, choke_groups=[],
               reason='No fine drum category confirmed; no fabricated cross-instrument kit.')
    kit_path = a.output/'DrumKits'/('pilot-'+style+'.json')
    if not kit_path.exists():
        atomic(kit_path, kit)
    style_path = a.output/'Knowledge/MusicStyles'/(style+'.json')
    style_value = dict(id=style, kit_id=kit['id'],
           tempo_recommendation=[low, high], recommendation=True, status='draft_requires_listening',
           rhythm='4/4; audition kick on quarters, snare/clap on 2 and 4, hats on eighths; adapt by style',
           sound='Choose only verified roles; synthwave/synthpop may use electronic toms and gated snare.',
           test_pattern_status='blocked_missing_confirmed_roles', pattern_beats={'kick':[0,1,2,3], 'snare':[1,3], 'closed-hat':[.5,1.5,2.5,3.5]})
    if not style_path.exists():
        atomic(style_path, style_value)
    md = a.output/'Knowledge/MusicStyles'/(style+'.md')
    if not md.exists():
        md.write_text(f'# {style}\n\nEntwurf, kein abgenommenes Kit. Tempoempfehlung {low}–{high} BPM.\n'
                      f'Kit-ID: `{kit["id"]}`. Alle Rollen offen. Erst Rollen hören/bestätigen, dann Pattern erzeugen.\n', encoding='utf-8')
with (a.output/'Pilot-Uebersicht.csv').open('w', encoding='utf-8-sig', newline='') as stream:
    writer = csv.writer(stream, delimiter=';')
    writer.writerow(['id','instrument','note','velocity','category','peak_dbfs','sha256','duplicate_of','review'])
    for d in entries:
        writer.writerow([d['id'], d['instrument'], d['source']['note'], d['source']['velocity'], d['category'],
                         d['metrics']['peakDbfs'], d['sha256'], d['duplicate_of'], d['review_status']])
summary = dict(inventory_entries=json.loads((a.output/'inventory.json').read_text(encoding='utf-8'))['count'],
               inspected_instruments=3, rendered_instruments=len({d['instrument'] for d in entries}),
               probes=len(entries), unique_wavs=len(seen), silent_probes=sum(d['category']=='silent' for d in entries),
               non_silent_probes=sum(d['category']!='silent' for d in entries), confirmed_drum_roles=0,
               playable_complete_kits=0, style_drafts=6, full_scan_approved=False)
atomic(a.output/'pilot-summary.json', summary)
print(json.dumps(summary))
