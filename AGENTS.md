# Работа с Boobees Valuables

Ветка `codex/mod-source-0.2.16` содержит код и ресурсы десяти предметов для R.E.P.O. Начни с участка, который меняет задача.

## Сборка из чистого клона

Нужны Git, PowerShell 7 (`pwsh`), .NET 9 SDK и HTTPS-доступ к NuGet, реестру BepInEx и Thunderstore. В корне клона выполни одну команду:

```powershell
./mod/tools/build.ps1 -PublicReferences
```

Результат — `dist/BoobeesValuables-0.2.16.zip`. Скрипт скачивает закреплённые библиотеки для компиляции в рабочий каталог сборки и проверяет их SHA-256. Все ресурсы мода лежат в Git. Для повторной сборки укажи новый `-OutputDirectory`.

Для версии 0.2.16 публичный GameLibs отстаёт от API игры 0.5.1. Скрипт подготовки зависимостей обновляет в сборочной копии сигнатуру `PhysGrabObject.OverrideMaterial` до используемого игрой типа `UnityEngine.PhysicsMaterial`. Это проверено для текущих вызовов мода. При добавлении обращений к новым API проверь их по целевой версии игры. Команда сборки с библиотеками установленной игры приведена в [README](README.md#building-the-mod).

Сверка Windows-сборки с публичным ZIP 0.2.16 показала совпадение SHA-256 всех 66 файлов помимо DLL и одинаковые IL-инструкции в 258 телах методов плагина. В ссылках DLL различаются версии сборок BepInEx, REPOLib и Photon3Unity3D. Работу в игре проверяй отдельно по процедуре ниже. [Релиз для сравнения](https://thunderstore.io/c/repo/p/BooBees/BoobeesValuables/v/0.2.16/)

## Где менять мод

| Задача | Точка входа | Что проверить |
| --- | --- | --- |
| Регистрация и цены | [BoobeesPlugin.cs](mod/Runtime/BoobeesPlugin.cs) регистрирует пять базовых предметов. [CoopFactory.cs](mod/Runtime/CoopFactory.cs) регистрирует ещё пять из [каталога](production/meshy-regeneration-v2/throne-owner-0.2.12/prepared-assets/coop/catalog.json). | Все десять входят в `Valuables - Generic`. Фотография создаётся камерой как отдельный сетевой prefab. |
| Эффекты, деньги и кооператив | [CoopRules.cs](mod/Runtime/CoopRules.cs) задаёт правила. [CoopValuable.cs](mod/Runtime/CoopValuable.cs) применяет их и передаёт состояние по сети. [ValuableNoise.cs](mod/Runtime/ValuableNoise.cs) сообщает о шуме врагам. | Проверь повторный вызов, отказ действия и состояние у клиента. При успешной печати камера передаёт фотографии ровно 600. |
| Геометрия, коллайдеры и спавн | [PropAssets.cs](mod/Runtime/PropAssets.cs) загружает BVB и карты. [PropColliders.cs](mod/Runtime/PropColliders.cs) и [PropPlacement.cs](mod/Runtime/PropPlacement.cs) задают опоры, центр масс и размещение. | Проверяй визуальную модель и коллайдеры вместе, включая запас на физический контакт. Для устойчивости важна ориентация после отпускания. |
| Упаковка и версия | [build.ps1](mod/tools/build.ps1), [проект](mod/BoobeesValuables.csproj), [манифест](mod/packaging/manifest.json), атрибут `BepInPlugin` в коде. | При выпуске синхронизируй три версии. Скрипт автоматически выбирает подготовленные ресурсы только для 0.2.15 и 0.2.16. Для следующей версии явно передай `-PreparedAssets` с нужным каталогом или обнови выбор в скрипте. |

## Как проверить изменение

Для быстрых проверок достаточно .NET 9 SDK. Запускай блок PowerShell из корня. В каталоге `mod/tools` файл `global.json` выбирает установленный SDK 9.x. Это позволяет использовать локальный набор библиотек для тестов `net9.0`, в том числе на машине, где также установлен SDK 10. Отчёты появятся в `dist/checks`.

```powershell
$ErrorActionPreference='Stop'
$root=(Resolve-Path .).Path
$assetRoot=Join-Path $root 'production/meshy-regeneration-v2/throne-owner-0.2.12/prepared-assets'
$reports=Join-Path $root 'dist/checks'
New-Item -ItemType Directory -Force $reports | Out-Null
Push-Location mod/tools
try {
 dotnet run --project coop/CoopRulesTests.csproj -c Release -- "$reports/coop-rules.json"
 if ($LASTEXITCODE) {throw 'CoopRulesTests failed'}
 dotnet run --project coop/PhotoPaperChecks.csproj -c Release -- "$reports/photo-paper.json"
 if ($LASTEXITCODE) {throw 'PhotoPaperChecks failed'}
 dotnet run --project coop/CoopAssetChecks.csproj -c Release -- "$assetRoot/coop" "$reports/coop-assets.json"
 if ($LASTEXITCODE) {throw 'CoopAssetChecks failed'}
} finally {Pop-Location}
```

Для проверки собранного ZIP выполни команду сборки из README, затем из корня запусти следующий блок. Если ZIP с таким именем уже есть, передай сборщику новый каталог через `-OutputDirectory` и подставь полученный путь.

```powershell
$zip = (Resolve-Path 'dist/BoobeesValuables-0.2.16.zip').Path
$reports = (New-Item -ItemType Directory -Force 'dist/checks').FullName
Push-Location mod/tools
try {
    dotnet run --project placement/PlacementTests.csproj -c Release -- $zip "$reports/placement.json"
    if ($LASTEXITCODE) { throw 'PlacementTests failed' }
} finally { Pop-Location }
```

Для проверки в игре используй [инструкцию по изолированному запуску](mod/tools/README.txt). Для неё нужна отдельная тестовая копия игры с маркером владения, зависимостями и проверяемым плагином. Запусти `run-smoke.ps1` с новой папкой отчёта. Проверь `run.json`, включая `isolationVerified` и `originalDataUnchanged`. Для проверки кооператива зафиксируй наблюдения на хосте и клиенте.

## Где искать опыт прошлых ошибок

| Симптом | Что уже известно |
| --- | --- |
| Предмет входит в стену, пол или опрокидывается после отпускания | [Разбор размещения](.agents/skills/repo-mod-valuable-prefab/references/boobees-placement.md), [отчёт 0.2.14](docs/verification/0.2.14.json) и [сценарии 0.2.15](docs/verification/0.2.15.json). Последний отчёт содержит углы отпускания, результаты на плоском полу и пределы измерений. |
| Цена расходится у игроков или враг не реагирует на звук | [Разбор цены, сетевых событий и шума](.agents/skills/repo-mod-valuable-interactions/references/boobees-value-and-coop.md). В [отчёте 0.2.16](docs/verification/0.2.16.json) записаны радиусы, интервал и проверки кода. Реакция врагов и синхронизация Photon требуют игрового прогона. |
| Из тестовой копии меняются сохранения игрока | [Разбор утечки через REPOLib](.agents/skills/repo-mod-test-isolation/references/boobees-save-isolation.md) и [порядок запуска](mod/tools/README.txt). Изоляцию проверяют по фактическому пути Unity и записи сохранения. |

Для других задач открой соответствующий `SKILL.md` в [.agents/skills](.agents/skills). Там собраны практики по дизайну, prefab, взаимодействиям, проверке предметов, инструментам, отладке, упаковке, изоляции тестов и ведению изменений. Копии и вложенные разборы взяты из [Karikatun/repo-skills, коммит 023864d](https://github.com/Karikatun/repo-skills/tree/023864d7854f374444bb4a9b1e345370bf1077f7).

При исправлении ошибки запиши версию, воспроизводимый сценарий, результат до и после изменения и условия, в которых он проверен. Добавляй повторно применимый вывод рядом с соответствующей процедурой.
