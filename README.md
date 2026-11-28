# Boobees Valuables

Ten bee-themed valuables for R.E.P.O.

| | |
| :---: | :---: |
| **Honey Tin**<br>![Honey Tin](https://raw.githubusercontent.com/Karikatun/boobees-valuables/5a262612da65682f956c8448cc0ac1892fa543cb/images/honey-tin.png) | **Boo Box**<br>![Boo Box](https://raw.githubusercontent.com/Karikatun/boobees-valuables/5a262612da65682f956c8448cc0ac1892fa543cb/images/boo-box.png)<br>Custom sound and animation. |
| **Hive Radio**<br>![Hive Radio](https://raw.githubusercontent.com/Karikatun/boobees-valuables/5a262612da65682f956c8448cc0ac1892fa543cb/images/hive-radio.png)<br>Custom music while held. | **Boo Camera**<br>![Boo Camera](https://raw.githubusercontent.com/Karikatun/boobees-valuables/5a262612da65682f956c8448cc0ac1892fa543cb/images/boo-camera.png)<br>Printed photos, custom sound and flash. |
| **Honeycomb Lantern**<br>![Honeycomb Lantern](https://raw.githubusercontent.com/Karikatun/boobees-valuables/5a262612da65682f956c8448cc0ac1892fa543cb/images/honeycomb-lantern.png)<br>Warm glow. | **Boo Throne**<br>![Boo Throne](https://raw.githubusercontent.com/Karikatun/boobees-valuables/ae89eef85a6ec561772dc97119c53a86d890461f/images/boo-throne.png)<br>Bouncy physics and animation. |
| **Ghost Bee Snow Globe**<br>![Ghost Bee Snow Globe](https://raw.githubusercontent.com/Karikatun/boobees-valuables/5a262612da65682f956c8448cc0ac1892fa543cb/images/ghost-bee-snow-globe.png) | **Boo Bidons**<br>![Boo Bidons](https://raw.githubusercontent.com/Karikatun/boobees-valuables/5a262612da65682f956c8448cc0ac1892fa543cb/images/boo-bidons.png)<br>Liquid animation and custom sound. |
| **Cast-Iron Boo-Bee**<br>![Cast-Iron Boo-Bee](https://raw.githubusercontent.com/Karikatun/boobees-valuables/5a262612da65682f956c8448cc0ac1892fa543cb/images/cast-iron-boo-bee.png)<br>Custom sound and animation. | **Boo Hug Pillow**<br>![Boo Hug Pillow](https://raw.githubusercontent.com/Karikatun/boobees-valuables/5a262612da65682f956c8448cc0ac1892fa543cb/images/boo-hug-pillow.png)<br>Custom sound and animation. |

## Building the mod

Version 0.2.16 uses the plugin source in `mod/Runtime`. To build a release package, install a .NET SDK and have R.E.P.O., BepInEx 5 and REPOLib 4.5.1 available locally.

The packaging script reads models, textures, audio, the package icon and gallery images. Extract those files from your copy of the BoobeesValuables 0.2.16 release as shown below. Run the commands from the repository root and substitute local paths.

```powershell
$release = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString())
Expand-Archive -LiteralPath '<path to BoobeesValuables-0.2.16.zip>' -DestinationPath $release
Copy-Item -LiteralPath (Join-Path $release 'icon.png') -Destination 'mod/packaging/icon.png'
Copy-Item -LiteralPath (Join-Path $release 'images') -Destination 'mod/packaging' -Recurse -Force
./mod/tools/build.ps1 -PreparedAssets (Join-Path $release 'plugins/BoobeesValuables/assets') -GameRoot '<R.E.P.O. folder>' -BepInExCore '<BepInEx/core folder>' -RepoLibPath '<path to REPOLib.dll>'
```

The resulting archive is `dist/BoobeesValuables-0.2.16.zip`. To rebuild, pass a fresh output directory with `-OutputDirectory`.
