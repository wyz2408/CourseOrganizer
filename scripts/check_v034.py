"""Focused static audit. Not a C# type check or Windows execution."""
from pathlib import Path
import json,re,subprocess,sys,hashlib,xml.etree.ElementTree as ET
root=Path(__file__).resolve().parents[1]; app=root/'src/CourseOrganizer.App'
result=subprocess.run([sys.executable,str(root/'scripts/static_check.py')],capture_output=True,text=True)
syntax=json.loads((root/'docs/static-check.json').read_text())
checks=[]
def check(name,ok): checks.append({'check':name,'passed':bool(ok)})
check('Available syntax/XML/project checks',result.returncode==0)
sources='\n'.join(p.read_text() for p in app.rglob('*.cs'))
for token in ['CommandWrapPanel','ShowSearch(', 'MoveCourse(', 'crossSemesterTarget','upButton','importButton','FileOpenPicker','FolderPicker','ReorderSemester(', 'MoveTo(', 'OpenSelectedSemester', 'XamlReader.Load']:
    check('Removed '+token,token not in sources)
keys=set(); xkey='{http://schemas.microsoft.com/winfx/2006/xaml}Key'
for path in app.rglob('*.xaml'):
    for e in ET.parse(path).iter():
        if xkey in e.attrib:
            check('Unique resource '+e.attrib[xkey],e.attrib[xkey] not in keys);keys.add(e.attrib[xkey])
refs=set(re.findall(r'(?:Ui\.)?(?:Style|DataTemplate)\("([^"\n]+)"',sources))
for path in app.rglob('*.xaml'):refs.update(re.findall(r'\{StaticResource\s+([^}\s]+)',path.read_text()))
check('Application resources resolve',refs<=keys)
check('CS1503 fix retained','ManagementPanel(FrameworkElement commands, FrameworkElement content)' in sources)
check('Native button-anchored filter','searchFilterButton.Flyout = BuildSearchFilter()' in sources and 'filter.ShowAt(search)' not in sources)
check('Immediate semester insertion and stable collection','semesterList.CanReorderItems = false' in sources and 'PreviewSemesterInsertion' in sources and 'ObservableCollection<SemesterRow>' in sources)
check('Course title','title.Text = Path.GetFileName(course ?? current)' in sources)
check('Removed switch hint and retained author','切换学期' not in sources and '2408_nb & 香草馨元' in sources)
management=(app/'MainWindow.Management.cs').read_text()
check('Persistent management controls', 'managementHost.Content = null' not in management and '.Parent is Panel' not in management and 'managementPages.Children.Add(semesterPage)' in management)
check('Attach semester controls once',management.count('listHost.Children.Add(semesterList)')==1 and management.count('content.Children.Add(semesterEditor)')==1)
check('No init-only bindable records', not re.search(r'\[Microsoft.UI.Xaml.Data.Bindable\]\s*public\s+(?:sealed\s+)?record',sources))
check('Primary dialog default','ContentDialogButton.Primary' in (app/'Views/Ui.cs').read_text())
check('No scan after normal reorder','await RefreshSemesters(semester)' not in (app/'MainWindow.SemesterOrder.cs').read_text().split('if (refreshDeferred)')[0])
check('Presenter corners and transparent disabled buttons','presenter.CornerRadius' in sources and 'ButtonBackgroundDisabled' in sources)
check('No recursive count before delete','var counts = await Task.Run' not in (app/'MainWindow.Dialogs.cs').read_text())
check('Drag session release retained','d.Complete()' in sources and 'await TransferBatch(paths, target!, !copy)' in sources)
for name,digest in json.loads((root/'docs/v032-safety-baseline.json').read_text()).items():
    check('Unchanged '+name,hashlib.sha256((root/name).read_bytes()).hexdigest()==digest)
project=ET.parse(app/'CourseOrganizer.App.csproj')
check('EXE and window icon',project.findtext('.//ApplicationIcon')=='Assets/AppIcon.ico' and 'AppWindow.SetIcon' in sources)
for content in project.findall('.//Content') + project.findall('.//None'):
    for item in content.attrib.get('Include','').split(';'):
        if item: check('Asset exists '+item,(app/item.replace('\\','/')).is_file())
check('Icon not explicitly indexed twice',not any('AppIcon.ico' in x.attrib.get('Include','') for x in project.findall('.//Content')))
check('No toolbar overflow', 'var more = Add(' not in sources and 'undoButton = Add(' in sources)
check('Version matches', ET.parse(root/'Directory.Build.props').findtext('.//Version')=='0.3.4' and 'V0.3.4' in (app/'MainWindow.Settings.cs').read_text())
errors=[c['check'] for c in checks if not c['passed']]
report={'version':'0.3.4','kind':'static-only','checks':checks,'errors':errors,
    'syntax_skipped':[c for c in syntax['checks'] if 'SKIP' in c],
    'not_verified':['C# type checking / Windows build','Reported component exception at runtime','WinUI rendering / drag / DPI / performance']}
(root/'docs/v034-static-audit.json').write_text(json.dumps(report,ensure_ascii=False,indent=2),encoding='utf-8')
print(json.dumps({'checks':len(checks),'errors':errors,'skipped':report['syntax_skipped']},ensure_ascii=False))
sys.exit(bool(errors))
