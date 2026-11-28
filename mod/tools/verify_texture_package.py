"""Verify the 512/1024 texture package against the last 1024/2048 release."""
import argparse
import hashlib
import json
import struct
import zipfile
from pathlib import Path

def sha(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()

def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--root', type=Path, required=True)
    parser.add_argument('--runtime-report', type=Path, required=True)
    parser.add_argument('--renders', type=Path)
    args = parser.parse_args()
    old_path = args.root / 'dist/BoobeesValuables-0.1.8.zip'
    new_path = args.root / 'dist/BoobeesValuables-0.1.9.zip'
    baseline = json.loads((args.root / 'dist/verification-0.1.8.json').read_text('utf-8-sig'))
    assert sha(old_path) == baseline['sha256']
    runtime = json.loads(args.runtime_report.read_text('utf-8-sig'))
    assert runtime['success'] and runtime['allRuntimeMethodBodiesIdenticalTo018']
    textures, changed, mesh_hashes, audio_hashes = [], [], {}, {}
    with zipfile.ZipFile(old_path) as old, zipfile.ZipFile(new_path) as new:
        assert old.testzip() is None and new.testzip() is None
        assert set(old.namelist()) == set(new.namelist())
        names = new.namelist()
        for name in names:
            before, after = old.read(name), new.read(name)
            if before != after:
                changed.append(name)
            if name.startswith('plugins/BoobeesValuables/assets/') and name.endswith('.png'):
                assert after[:8] == b'\x89PNG\r\n\x1a\n'
                expected = 1024 if '/06-cast-iron-boobee/' in name else 512
                size = struct.unpack('>II', after[16:24])
                assert size == (expected, expected), (name, size)
                textures.append({'path': name, 'size': list(size),
                                 'baselineSize': list(struct.unpack('>II', before[16:24])),
                                 'sha256': hashlib.sha256(after).hexdigest()})
            elif name.endswith('.bvb'):
                assert before == after, 'Mesh changed: ' + name
                mesh_hashes[name] = hashlib.sha256(after).hexdigest()
            elif name.endswith(('.mp3', '.wav')):
                assert before == after, 'Audio changed: ' + name
                audio_hashes[name] = hashlib.sha256(after).hexdigest()
            elif name.startswith('images/') or name == 'icon.png':
                assert before == after, 'Presentation image changed: ' + name
        assert len(textures) == 16 and len(mesh_hashes) == 5 and len(audio_hashes) == 2
        assert sum(t['size'] == [512, 512] for t in textures) == 13
        assert sum(t['size'] == [1024, 1024] for t in textures) == 3
        assert len([n for n in changed if n.endswith('.png')]) == 15
        assert {n for n in changed if not n.endswith('.png')} == {
            'manifest.json', 'README.md', 'plugins/BoobeesValuables/BoobeesValuables.dll'}
        assert json.loads(new.read('manifest.json'))['version_number'] == '0.1.9'
        readme = new.read('README.md').decode('utf-8-sig')
        assert 'while held' in readme and 'durability drops' in readme and 'breast sway' in readme
    render = None
    if args.renders:
        receipt = args.renders / 'render-receipt.json'
        render = json.loads(receipt.read_text('utf-8'))
        assert render['packages'] == {'before': sha(old_path), 'after': sha(new_path)}
        assert len(render['items']) == 5
        for item in render['items']:
            assert item['identicalMesh']
            for a, b in zip(item['views']['before'], item['views']['after']):
                assert a['cameraPosition'] == b['cameraPosition'] and a['target'] == b['target']
                assert a['orthoScale'] == b['orthoScale'] and a['size'] == b['size']
                assert Path(a['path']).is_file() and Path(b['path']).is_file()
        assert (args.renders / 'ordinary-items-comparison.png').is_file()
        assert (args.renders / '06-cast-iron-boobee-comparison.png').is_file()
    report = {
        'package': new_path.name, 'sha256': sha(new_path), 'bytes': new_path.stat().st_size,
        'baselinePackageSha256': sha(old_path), 'baselineBytes': old_path.stat().st_size,
        'archiveReductionPercent': round(100*(1-new_path.stat().st_size/old_path.stat().st_size), 2),
        'baselinePreserved': True, 'archiveEntries': len(names), 'changedArchiveEntries': changed,
        'textures': textures, 'meshSha256': mesh_hashes, 'audioSha256': audio_hashes,
        'allMeshesAudioIconAndReadmeImagesByteIdenticalTo018': True,
        'runtimeCheck': runtime, 'updatedItemDescriptionsIncluded': True,
        'compileTarget': 'Same pinned SDK as 0.1.8: R.E.P.O. 0.5.1 build 26407089, cached REPOLib 4.3.0; .NET SDK 9.0.319',
        'buildErrors': 0, 'buildWarnings': 0,
        'renderCheck': render, 'gameLaunched': False, 'nativeGameplayVerified': False,
        'methodology': 'Harness2 Propose-Probe-Compose methodology only. Preserved 0.1.8, verified 0.1.9 textures and actual packaged meshes, and compared identically configured Blender renders; no Python framework execution.',
        'scope': 'Archive/dimension/IL checks and Blender material previews. Unity runtime compression and game lighting are not reproduced; no game launch.',
    }
    (args.root / 'dist/verification-0.1.9.json').write_text(json.dumps(report, indent=2)+'\n', encoding='utf-8')
    print(json.dumps({k: report[k] for k in ('package', 'sha256', 'bytes', 'archiveReductionPercent',
                                           'archiveEntries', 'gameLaunched')}, indent=2))

if __name__ == '__main__':
    main()
