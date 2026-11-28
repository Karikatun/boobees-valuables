Boobees private game tests

Use run-smoke.ps1 as the only game-test entry point. Close every R.E.P.O.
process first and use the existing owned Boobees isolated-game clone.

  ./mod/tools/run-smoke.ps1 -CloneDirectory <owned-clone> -EvidenceDirectory <new-folder>

The runner builds the preloader and probe from these sources, replaces the
retired Obruchnik test preloader inside the private clone, backs up original
save/settings bytes, and compares the full original file set after exit.
Every test needs a new evidence directory. A changed original file fails the run.

The preloader changes UnityEngine.Application.persistentDataPath itself before
plugins load. REPOLib and cached paths therefore use the same private userdata
directory as the game. All 13 public PlayerPrefs methods use private memory.
Missing ownership, a wrong root, a changed Unity API or a patching error ends
the private process with exit code 73; BepInEx cannot continue past the failure.
The probe verifies this run's version-2 receipt and actual Unity data path and
forces a private meta-save write. Keep both gates; a PID/Assembly-CSharp receipt
alone does not prove that REPOLib is isolated.

Do not patch or install test files into the Steam game or a play profile.
Do not copy an isolation-patched REPOLib DLL into the test clone: the Unity API
redirect is the single isolation mechanism. Old ad hoc launch commands omit
-boobees-test-root and are rejected by the new preloader.

Offline regression checks (.NET 10 SDK; no game launch):

  dotnet run --project mod/tools/isolation/IsolationTests.csproj -c Release -p:GameRoot=<owned-clone> -- <fresh-evidence-folder> <owned-clone>

These checks reproduce the old omitted-plugin leak with temporary fixture
files, verify game/plugin writes and preferences isolation, check the actual
Unity DLL API, and exercise fail-closed child processes. A native game smoke
run is still needed to verify Unity startup and real ES3/REPOLib serialization.

All tools/**/*.cs are excluded from the release plugin. Test changes do not
require repacking or replacing the already released Boobees valuables archive.
