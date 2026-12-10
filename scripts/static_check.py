"""Structural checks only; not a replacement for dotnet build or Windows testing.
Optional: pip install tree-sitter tree-sitter-c-sharp
"""
from pathlib import Path
import xml.etree.ElementTree as ET
import json
root=Path(__file__).resolve().parents[1]
errors=[];checks=[]
for p in list(root.rglob('*.csproj'))+list(root.rglob('*.props'))+list(root.rglob('*.xaml'))+list(root.rglob('*.manifest')):
 try: ET.parse(p); checks.append('XML '+str(p.relative_to(root)))
 except Exception as e: errors.append(str(p)+': '+str(e))
try:
 import tree_sitter,tree_sitter_c_sharp
 parser=tree_sitter.Parser(tree_sitter.Language(tree_sitter_c_sharp.language()))
 for p in root.rglob('*.cs'):
  data=p.read_bytes(); tree=parser.parse(data)
  def inspect(n):
   if n.type=='ERROR' or n.is_missing: errors.append(f'{p.relative_to(root)}:{n.start_point}: {data[n.start_byte:n.end_byte][:160]!r}')
   for c in n.children: inspect(c)
  inspect(tree.root_node);checks.append('C# syntax '+str(p.relative_to(root)))
except ImportError: checks.append('SKIP C# syntax parser unavailable')
for p in root.rglob('*.csproj'):
 tree=ET.parse(p)
 for x in tree.findall('.//ProjectReference'):
  target=p.parent/x.attrib['Include'].replace('\\','/')
  if not target.exists(): errors.append('Missing reference '+str(target))
report={'kind':'static-only','checks':checks,'errors':errors,'not_executed':['C# type checking / compilation','core runtime tests','WinUI runtime tests','Windows filesystem fault-injection tests']}
(root/'docs'/'static-check.json').write_text(json.dumps(report,ensure_ascii=False,indent=2),encoding='utf-8')
print(json.dumps(report,ensure_ascii=False,indent=2))
raise SystemExit(bool(errors))
