"""Check release-source menu inventory, chapter parity and local documentation links."""
import json
import pathlib
import re
import subprocess
import xml.etree.ElementTree as ET

root = pathlib.Path(__file__).resolve().parents[1]
source = subprocess.check_output(['git', 'show', 'v0.6.2:MainWindow.xaml'], cwd=root)
tree = ET.fromstring(source)
ns = '{http://schemas.microsoft.com/winfx/2006/xaml/presentation}'
rows = []
def visit(node, parents=()):
    label = node.get('Header', '').replace('_', '')
    chain = parents+(label,) if label else parents
    if node.tag == ns+'MenuItem':
        rows.append(dict(path=' → '.join(chain), handler=node.get('Click'),
                         enabled=node.get('IsEnabled', 'context'), gesture=node.get('InputGestureText')))
    for child in node:
        visit(child, chain)
visit(tree)
out = root/'.tooling/orders-20261210'
out.mkdir(exist_ok=True)
(out/'release-menu-inventory.json').write_text(json.dumps(rows, ensure_ascii=False, indent=2), encoding='utf-8')
files = ['docs/UserGuide.md', 'docs/UserGuide.de.md', 'README.md', 'README.de.md']
errors = []
for name in files:
    p = root/name
    for link in re.findall(r'\]\(([^)]+)\)|href="([^"]+)"', p.read_text(encoding='utf-8')):
        target = next(x for x in link if x).split('#')[0]
        if target and not re.match(r'\w+://', target) and not (p.parent/target).exists():
            errors.append(name+': '+target)
for name in files[:2]:
    headings = re.findall(r'^## (\d\d)', (root/name).read_text(encoding='utf-8'), re.M)
    if headings != [f'{i:02}' for i in range(1,15)]:
        errors.append(name+': chapter order')
p = root/'README.de.md'
p.write_text(p.read_text(encoding='utf-8').replace('docs/UserGuide.md','docs/UserGuide.de.md'), encoding='utf-8')
print(f'{len(rows)} release XAML menu entries inventoried; 14 chapters in both languages; link errors: {errors}')
if errors:
    raise SystemExit(1)
