from pathlib import Path
import hashlib,json,zipfile,re,uuid
root=Path(__file__).resolve().parent
src=root/'Package'
url='https://raw.githubusercontent.com/beijiangx/BeiJiangWorkbench/main/'
manifest=json.loads((src/'package.json').read_text('utf8'))
name=manifest['name']
version=manifest['version']
assert re.fullmatch(r'\d+\.\d+\.\d+',version)
for p in sorted(src.rglob('*')):
    if p.suffix=='.meta': continue
    m=Path(str(p)+'.meta')
    if m.exists(): continue
    guid=uuid.uuid5(uuid.NAMESPACE_URL,name+'/'+p.relative_to(src).as_posix()).hex
    importer='folderAsset: yes\nDefaultImporter' if p.is_dir() else {'.cs':'MonoImporter','.asmdef':'AssemblyDefinitionImporter','.png':'TextureImporter','.json':'PackageManifestImporter'}[p.suffix]
    data='fileFormatVersion: 2\nguid: '+guid+'\n'+importer+':\n  externalObjects: {}\n'
    if p.suffix=='.png':
        template=(src/'Editor/Core/BeiJiangAvatar.png.meta').read_text('utf8')
        data=data.split('TextureImporter:')[0]+'TextureImporter:'+template.split('TextureImporter:',1)[1]
    if p.suffix=='.cs':data+='  serializedVersion: 2\n  defaultReferences: []\n  executionOrder: 0\n  icon: {instanceID: 0}\n'
    m.write_text(data,encoding='utf8',newline='\n')
file='dist/'+name+'-'+version+'.zip'
dest=root/file
dest.parent.mkdir(exist_ok=True)
index=root/'index.json'
listing=json.loads(index.read_text('utf8')) if index.exists() else dict(name='北酱工作台',id='com.beijiangx.vpm',url=url+'index.json',author='beijiangx',packages={})
versions=listing['packages'].setdefault(name,{'versions':{}})['versions']
files={p.relative_to(src).as_posix():p.read_bytes() for p in sorted(src.rglob('*')) if p.is_file()}
if version in versions:
    with zipfile.ZipFile(dest) as z:
        if {n:z.read(n) for n in z.namelist()}!=files:raise SystemExit('Change Package/package.json version before publishing changes')
    assert hashlib.sha256(dest.read_bytes()).hexdigest()==versions[version]['zipSHA256']
else:
    with zipfile.ZipFile(dest,'w') as z:
        for path,data in files.items(): z.writestr(zipfile.ZipInfo(path),data,compress_type=zipfile.ZIP_DEFLATED)
    versions[version]=dict(manifest,url=url+file,zipSHA256=hashlib.sha256(dest.read_bytes()).hexdigest())
    index.write_text(json.dumps(listing,ensure_ascii=False,indent=2)+'\n',encoding='utf8')
print('Verified',file,len(files))
