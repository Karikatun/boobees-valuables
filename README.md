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

Version 0.2.17 targets R.E.P.O. 0.5.4 (Unity 6000.3.28f1) and includes the plugin source, models, textures, sounds and packaging images. From a fresh clone, use PowerShell 7 and the .NET 10 SDK. The first command below downloads compile-time references over HTTPS and builds the mod.

```powershell
./mod/tools/build.ps1 -PublicReferences
```

The resulting archive is `dist/BoobeesValuables-0.2.17.zip`. For another build, pass a fresh directory with `-OutputDirectory`. The public build uses versioned downloads from NuGet.org, the BepInEx feed and Thunderstore. The plugin targets .NET Standard 2.1 for Unity Mono. Offline test executables target .NET 10. The portable build uses Unity 6000.3.26 reference assemblies and GameLibs 0.4.4 with the Unity 6 material signature. The exact local build uses the managed assemblies shipped with game 0.5.4. See the [reference restore script](mod/tools/restore-public-references.ps1).

To build against your own installed game, use this command instead:

```powershell
./mod/tools/build.ps1 -GameRoot '<R.E.P.O. folder>' -BepInExCore '<BepInEx/core folder>' -RepoLibPath '<path to REPOLib.dll>'
```

For development, testing and project-specific agent skills, see the [agent guide](AGENTS.md).
