using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using BepInEx;
using HarmonyLib;
using Photon.Pun;
using REPOLib.Modules;
using UnityEngine;

[BepInPlugin("bzone.boobees.smoke", "Boobees isolated game smoke check", "0.1.0")]
[BepInDependency("bzone.boobeesvaluables")]
public sealed class BoobeesSmoke : BaseUnityPlugin
{
    private string output;
    private Report report = new Report();

    private void Awake()
    {
        try
        {
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-boobees-smoke");
            if (index < 0 || index + 1 >= args.Length)
                throw new InvalidOperationException("The private probe requires the canonical smoke runner.");
            output = args[index + 1];
            VerifyIsolation();
        }
        catch (Exception error)
        {
            // A thrown plugin Awake exception is caught by BepInEx; stop the process instead.
            Console.Error.WriteLine("BOOBEES PROBE ISOLATION FAILED: " + error.Message);
            Environment.Exit(73);
            throw;
        }
        Stage("Private native smoke probe started.");
        Application.runInBackground = true;
        AudioListener.volume = 0;
        StartCoroutine(Capture(Run()));
    }

    private IEnumerator Capture(IEnumerator work)
    {
        while (true)
        {
            object step;
            try
            {
                if (!work.MoveNext()) break;
                step = work.Current;
            }
            catch (Exception exception)
            {
                File.WriteAllText(Path.Combine(output, "smoke-error.txt"), exception.ToString());
                Logger.LogError(exception);
                Application.Quit(1);
                yield break;
            }
            yield return step;
        }
        report.success = true;
        File.WriteAllText(Path.Combine(output, "smoke.json"), JsonUtility.ToJson(report, true));
        Application.Quit(0);
    }

    private IEnumerator Run()
    {
        report.gameVersion = Application.version;
        report.unityVersion = Application.unityVersion;
        VerifyIsolation();
        float deadline = Time.realtimeSinceStartup + 75;
        while (!RunManager.instance || !GameManager.instance || !StatsManager.instance ||
               !DataDirector.instance || !SemiFunc.MenuLevel())
        {
            Require(Time.realtimeSinceStartup < deadline,
                $"Native menu did not load. Scene={UnityEngine.SceneManagement.SceneManager.GetActiveScene().name}, " +
                $"run={!!RunManager.instance}, game={!!GameManager.instance}, stats={!!StatsManager.instance}, " +
                $"mainMenu={!!MainMenuOpen.instance}, menuManager={!!MenuManager.instance}.");
            yield return null;
        }

        yield return new WaitForSecondsRealtime(2);
        Require(MetaManager.instance != null, "MetaManager did not load in the private game.");
        string privateMeta = Path.Combine(Application.persistentDataPath, "MetaSave.es3");
        DateTime metaWriteBefore = File.Exists(privateMeta) ? File.GetLastWriteTimeUtc(privateMeta) : DateTime.MinValue;
        MetaManager.instance.Save();
        Require(File.Exists(privateMeta) && File.GetLastWriteTimeUtc(privateMeta) > metaWriteBefore &&
                File.Exists(Path.Combine(Application.persistentDataPath, "MetaSaveModded.es3")),
                "Native and REPOLib meta-save paths were not exercised inside the private data directory.");
        Stage("Native and REPOLib meta-save writes verified inside private userdata.");
        var catalog = Valuables.RegisteredValuables.Where(record => record.PrefabName.StartsWith("Boobees ")).ToArray();
        Require(catalog.Length == 5, "Expected five native REPOLib registrations, got " + catalog.Length);
        Stage("Native menu and five REPOLib registrations ready.");
        GameManager.instance.SetGameMode(0);
        if (MenuManager.instance != null) MenuManager.instance.PageCloseAll();
        SemiFunc.MenuActionSingleplayerGame(null, null);

        deadline = Time.realtimeSinceStartup + 75;
        while (!LevelGenerator.Instance || !LevelGenerator.Instance.Generated ||
               !GameDirector.instance || SemiFunc.MenuLevel() ||
               UnityEngine.Object.FindFirstObjectByType<PhysGrabber>() == null)
        {
            Require(Time.realtimeSinceStartup < deadline, "Native singleplayer level did not load.");
            yield return null;
        }
        yield return new WaitForSecondsRealtime(2);

        var grabber = UnityEngine.Object.FindFirstObjectByType<PhysGrabber>();
        var lanternRegistration = catalog.Single(record => record.PrefabName.Contains("Honeycomb Lantern"));
        GameObject SpawnLantern(Vector3 position, Quaternion rotation) =>
            Valuables.SpawnValuable(lanternRegistration, position, rotation);
        bool calibrateLantern = Environment.GetCommandLineArgs().Contains("-boobees-lantern-calibrate");
        if (calibrateLantern)
        {
            IEnumerator setup = CheckLanternOnLoadedFloor(SpawnLantern, true);
            while (setup.MoveNext()) yield return setup.Current;
            yield break;
        }

        var instances = new List<GameObject>();
        Mesh beeRestMesh = null;
        foreach (var record in catalog)
        {
            var transform = grabber.transform;
            Vector3 p = transform.position + transform.right * ((instances.Count - 2) * 1.8f)
                        + transform.forward * 2.5f + Vector3.up * .75f;
            var instance = Valuables.SpawnValuable(record, p, Quaternion.identity);
            Require(instance != null, "Could not spawn " + record.PrefabName);
            instance.GetComponent<Rigidbody>().isKinematic = true;
            if (instance.name.Contains("Cast Iron"))
                beeRestMesh = instance.transform.Find("Boobees Visuals").GetComponentInChildren<MeshFilter>().sharedMesh;
            instances.Add(instance);
        }
        yield return null;
        yield return null;
        Physics.SyncTransforms();

        var rows = new List<PropResult>();
        foreach (GameObject instance in instances)
        {
            var valuable = instance.GetComponent<ValuableObject>();
            var source = instance.transform.Find("Boobees Visuals");
            var shells = instance.transform.Find("Boobees Hitboxes").GetComponentsInChildren<Collider>();
            Require(shells.Length > 1 && shells.All(part => part.enabled && part.bounds.size.sqrMagnitude > 0),
                    "Non-functional hitboxes: " + instance.name);
            var bounds = shells[0].bounds;
            foreach (Collider collider in shells) bounds.Encapsulate(collider.bounds);
            var physics = instance.GetComponent<PhysGrabObject>();
            Require(physics.colliders.Count == shells.Length, "Game did not index all grab hitboxes: " + instance.name);
            for (int i = 0; i < shells.Length; i++)
                Require(physics.FindColliderFromID(i) != null, "Missing collider ID on " + instance.name);

            MeshFilter[] meshes = source.GetComponentsInChildren<MeshFilter>();
            int triangles = meshes.Sum(m => m.sharedMesh.triangles.Length / 3);
            var renderers = source.GetComponentsInChildren<MeshRenderer>();
            Bounds renderBounds = renderers[0].bounds;
            foreach (var visual in renderers)
            {
                renderBounds.Encapsulate(visual.bounds);
                Require(visual.sharedMaterials.All(material => material.shader.name == "Standard"),
                        "Missing material shader on " + instance.name);
            }
            float errorSum = 0, maxGap = 0;
            int samples = 0;
            foreach (var part in meshes)
            {
                var points = part.sharedMesh.vertices;
                for (int i = 0; i < points.Length; i += 5)
                {
                    Vector3 sample = part.transform.TransformPoint(points[i]);
                    float gap = shells.Min(collider => Vector3.Distance(collider.ClosestPoint(sample), sample));
                    errorSum += gap;
                    maxGap = Mathf.Max(maxGap, gap);
                    samples++;
                }
            }
            if (instance.name.Contains("Cast Iron"))
                Require(renderBounds.size.x <= 1.5f && bounds.size.x <= 1.5f &&
                        instance.GetComponent<RoomVolumeCheck>().currentSize.x <= 1.5f &&
                        instance.GetComponent<Rigidbody>().centerOfMass.y - source.localPosition.y < -.3f,
                        "Statue over width budget or center of mass not lowered.");

            rows.Add(new PropResult
            {
                name = instance.name, mass = instance.GetComponent<Rigidbody>().mass, volumeType = valuable.volumeType.ToString(),
                triangles = triangles, colliders = shells.Length,
                convexHulls = shells.Count(c => c is MeshCollider hull && hull.convex),
                renderWidth = renderBounds.size.x, colliderWidth = bounds.size.x,
                meanVertexOverhang = errorSum / samples, maxVertexOverhang = maxGap, sampledVertices = samples,
                roomWidth = instance.GetComponent<RoomVolumeCheck>().currentSize.x
            });
        }
        report.props = rows.ToArray();
        File.WriteAllLines(Path.Combine(output, "hitboxes.tsv"),
            new[] { "name\tcolliders\tconvex_hulls\tmesh_width_m\tcollider_width_m\troom_width_m\tmean_surface_gap_m\tmax_surface_gap_m" }
                .Concat(rows.Select(row => FormattableString.Invariant(
                    $"{row.name}\t{row.colliders}\t{row.convexHulls}\t{row.renderWidth:F4}\t{row.colliderWidth:F4}\t{row.roomWidth:F4}\t{row.meanVertexOverhang:F4}\t{row.maxVertexOverhang:F4}"))));
        File.WriteAllText(Path.Combine(output, "spawn.json"), JsonUtility.ToJson(report, true));
        Stage("Five native spawns indexed their hitboxes and geometry.");

        if (Environment.GetCommandLineArgs().Contains("-boobees-compare-textures"))
            CaptureTextureFrames(instances, beeRestMesh);

        GameObject radio = instances.Single(i => i.name.Contains("Hive Radio"));
        var radioGrab = radio.GetComponent<PhysGrabObject>();
        var sound = radio.GetComponentInChildren<AudioSource>();
        Require(sound != null && !sound.isPlaying && Math.Abs(sound.clip.length - 30.466958f) < .01f,
                "Radio is not idle with the full selected WAV.");
        grabber.enabled = false;
        BeginFixtureHold(grabber, radioGrab);
        yield return new WaitForSecondsRealtime(.35f);
        Require(sound.isPlaying && sound.timeSamples > 0,
                $"Grab did not start the radio. Holders={radioGrab.playerGrabbing.Count}, " +
                $"playing={sound.isPlaying}, samples={sound.timeSamples}, paused={AudioListener.pause}.");
        report.radioStarts = true;
        EndFixtureHold(grabber, radioGrab);
        yield return new WaitForSecondsRealtime(.30f);
        Require(!sound.isPlaying, "Radio did not finish the release fade.");
        report.radioStops = true;
        BeginFixtureHold(grabber, radioGrab);
        yield return new WaitForSecondsRealtime(.25f);
        Require(sound.isPlaying && sound.time < .65f, "Re-grab did not restart at the beginning.");
        report.radioRestarts = true;
        report.radioClipSeconds = sound.clip.length;
        sound.timeSamples = sound.clip.samples - sound.clip.frequency / 5;
        yield return new WaitForSecondsRealtime(.42f);
        Require(!sound.isPlaying && radioGrab.playerGrabbing.Count > 0,
                "Radio continued after reaching the end with the item still held.");
        report.radioPlaysOnce = true;
        EndFixtureHold(grabber, radioGrab);

        GameObject bee = instances.Single(i => i.name.Contains("Cast Iron"));
        var valuableObject = bee.GetComponent<ValuableObject>();
        var detector = bee.GetComponent<PhysGrabObjectImpactDetector>();
        var value = AccessTools.Field(typeof(ValuableObject), "dollarValueCurrent");
        var breakEvent = AccessTools.Method(typeof(PhysGrabObjectImpactDetector), "BreakRPC");
        float before = (float)value.GetValue(valuableObject);
        Require(before > 50, "Native value did not initialize.");
        breakEvent.Invoke(detector, new object[] { 0f, bee.transform.position, 1, false, default(PhotonMessageInfo) });
        Require(GameObject.Find("Boobees ara ara") == null, "No-loss contact triggered the statue.");
        report.noLossSilent = true;
        breakEvent.Invoke(detector, new object[] { 25f, bee.transform.position, 1, true, default(PhotonMessageInfo) });
        Require((float)value.GetValue(valuableObject) < before, "Vanilla damage did not reduce value.");
        var emitter = GameObject.Find("Boobees ara ara");
        var beeSource = emitter != null ? emitter.GetComponent<AudioSource>() : null;
        Require(beeSource != null && beeSource.isPlaying,
                "Applied damage did not start ara ara.");
        bool swayBaseline = Environment.GetCommandLineArgs().Contains("-boobees-sway-baseline");
        float expectedBeeVolume = swayBaseline ? 1f : .60f;
        Require(Mathf.Abs(beeSource.volume - expectedBeeVolume) < .0001f,
            $"Expected ara ara at {expectedBeeVolume:P0} volume, measured {beeSource.volume:P0}.");
        report.beeSourceVolume = beeSource.volume;
        AudioClip beeClip = beeSource.clip;
        // Unity's MPEG decoder reports its padded PCM duration, not ffprobe's MP3 duration.
        Require(beeClip.frequency == 44100 && beeClip.channels == 2 &&
                beeClip.length >= .8f && beeClip.length <= 1.1f,
                $"Unexpected Lisa clip: {beeClip.frequency} Hz, {beeClip.channels} channels, {beeClip.length}s.");
        report.damageStarts = true;
        report.beeClipSeconds = beeClip.length;
        Stage("Validated native grab, release and confirmed damage sound paths.");

        IEnumerator gameplaySway = CheckGameplaySway(bee, beeRestMesh, grabber, value, breakEvent);
        while (gameplaySway.MoveNext()) yield return gameplaySway.Current;
        if (swayBaseline) yield break;

        IEnumerator sway = CheckBeeSway(bee, beeRestMesh);
        while (sway.MoveNext()) yield return sway.Current;

        var lantern = SpawnLantern(new Vector3(190f, 260f, 180f), Quaternion.identity);
        Require(lantern != null, "Could not spawn the lantern lighting fixture.");
        lantern.GetComponent<PhysGrabObject>().OverrideKinematic(3f);
        yield return null;
        CheckLanternGlow(lantern);
        if (Environment.GetCommandLineArgs().Contains("-boobees-lantern-room"))
        {
            IEnumerator room = CheckLanternOnLoadedFloor(SpawnLantern, false);
            while (room.MoveNext()) yield return room.Current;
        }
    }

    private IEnumerator CheckLanternOnLoadedFloor(Func<Vector3, Quaternion, GameObject> spawn, bool calibrate)
    {
        float deadline = Time.realtimeSinceStartup + 45f;
        while (!GameDirector.instance || GameDirector.instance.currentState != GameDirector.gameState.Main)
        {
            Require(Time.realtimeSinceStartup < deadline,
                $"The world camera never entered gameplay. State={GameDirector.instance?.currentState}, generated={LevelGenerator.Instance?.Generated}, level={LevelGenerator.Instance?.Level?.name}.");
            yield return null;
        }
        var player = UnityEngine.Object.FindFirstObjectByType<PhysGrabber>();
        var camera = GameDirector.instance.MainCamera;
        Require(camera != null && player != null, "Could not find the gameplay camera and player.");
        Vector3 forward = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up).normalized;
        Require(forward.sqrMagnitude > .9f, "Could not determine the room camera's horizontal direction.");
        Stage($"Room {LevelGenerator.Instance.Level.name}, state {GameDirector.instance.currentState}, native camera {camera.name} at {camera.transform.position}, player grab origin {player.transform.position}.");
        RaycastHit floor = FindRoomFloor(camera.transform.position, player.transform.position, forward);
        Require(floor.collider != null, "Could not find the native floor in front of the gameplay camera.");
        GameObject lantern = spawn(floor.point + Vector3.up * .18f, Quaternion.LookRotation(forward));
        Require(lantern != null, "Could not spawn the lantern on the native floor.");
        lantern.GetComponent<PhysGrabObject>().OverrideKinematic(3f);
        yield return null;
        RenderLanternInRoom(camera, lantern, floor, forward, calibrate);
        UnityEngine.Object.Destroy(lantern);
    }

    private RaycastHit FindRoomFloor(Vector3 eye, Vector3 player, Vector3 forward)
    {
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        var observed = new HashSet<string>();
        foreach (Vector3 anchor in new[] { eye, player + Vector3.up * 1.8f })
        {
            foreach (float distance in new[] { 1.5f, .8f, 0f, -.8f, -1.5f })
            {
                foreach (float side in new[] { 0f, .65f, -.65f })
                {
                    var hits = Physics.RaycastAll(anchor + forward * distance + right * side, Vector3.down, 10f, ~0,
                        QueryTriggerInteraction.Ignore).OrderBy(hit => hit.distance);
                    foreach (var hit in hits)
                    {
                        observed.Add($"{hit.collider.name} {hit.point} {hit.normal.y:F2}");
                        if (hit.normal.y > .85f && !hit.collider.attachedRigidbody &&
                            Mathf.Abs(hit.point.y - player.y) < 2f)
                        {
                            Stage($"Selected static floor ray hit {hit.collider.name} at {hit.point}.");
                            return hit;
                        }
                    }
                }
            }
        }

        var surfaces = UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsSortMode.None)
            .Where(collider => collider.enabled && !collider.isTrigger &&
                !collider.attachedRigidbody && collider.bounds.size.x >= 1.5f && collider.bounds.size.z >= 1.5f)
            .OrderBy(collider => (collider.bounds.center - player).sqrMagnitude).ToArray();
        Stage("Floor search hits: " + string.Join(", ", observed.Take(12)) + ". Static surfaces: " +
            string.Join(", ", surfaces.Take(12).Select(collider => collider.name + " " + collider.bounds.center)));
        foreach (Collider surface in surfaces)
        {
            Vector3 center = surface.bounds.center;
            var ray = new Ray(new Vector3(center.x, surface.bounds.max.y + 1f, center.z), Vector3.down);
            if (surface.Raycast(ray, out RaycastHit floor, surface.bounds.size.y + 2f) && floor.normal.y > .85f)
                return floor;
        }
        return default;
    }

    private void RenderLanternInRoom(Camera camera, GameObject lantern, RaycastHit floor, Vector3 forward, bool calibrate)
    {
        var light = lantern.GetComponentsInChildren<Light>().Single(source => source.name == "Boobees Lantern Glow");
        var torch = FlashlightController.Instance ? FlashlightController.Instance.spotlight : null;
        var target = RenderTexture.GetTemporary(640, 480, 24, RenderTextureFormat.ARGB32);
        var frame = new Texture2D(640, 480, TextureFormat.RGB24, false);
        Vector3 originalPosition = camera.transform.position;
        Quaternion originalRotation = camera.transform.rotation;
        RenderTexture oldTarget = camera.targetTexture;
        RenderTexture oldActive = RenderTexture.active;
        bool torchState = torch && torch.enabled;
        bool lightState = light.enabled;
        float intensity = light.intensity;
        float range = light.range;
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        try
        {
            camera.targetTexture = target;
            camera.transform.position = floor.point - forward * 1.45f + right * .16f + Vector3.up * .72f;
            camera.transform.LookAt(floor.point + Vector3.up * .14f);
            Vector3 tangent = (right - forward * .66f).normalized;
            var samples = new[] { .30f, .58f, .98f }.Select(distance =>
                camera.WorldToViewportPoint(floor.point + tangent * distance + Vector3.up * .002f)).ToArray();
            Require(samples.All(point => point.x > 0f && point.x < 1f && point.y > 0f && point.y < 1f && point.z > 0f),
                "The real room lighting sample is outside the gameplay camera.");
            if (torch) torch.enabled = false;

            Color[] without = Record("room-lantern-off", false, intensity, range);
            var comparisons = new List<RoomLightResult>
            {
                Reds("packaged", intensity, range, Record("room-lantern-packaged", true, intensity, range), without)
            };
            if (calibrate)
            {
                comparisons.Add(Reds("1.20 / 1.25m", 1.2f, 1.25f, Record("room-lantern-120", true, 1.2f, 1.25f), without));
                comparisons.Add(Reds("1.80 / 1.45m", 1.8f, 1.45f, Record("room-lantern-180", true, 1.8f, 1.45f), without));
            }
            else
            {
                comparisons.Add(Reds("0.1.5", .45f, .85f, Record("room-lantern-015", true, .45f, .85f), without));
                comparisons.Add(Reds("1.80 trial", 1.8f, 1.45f, Record("room-lantern-180", true, 1.8f, 1.45f), without));
            }
            File.WriteAllLines(Path.Combine(output, "room-lantern.tsv"),
                new[] { "variant\tintensity\trange_m\tred_near\tred_middle\tred_far" }
                .Concat(comparisons.Select(row => FormattableString.Invariant(
                    $"{row.variant}\t{row.intensity:F3}\t{row.radius:F3}\t{row.warmNear:F4}\t{row.warmMiddle:F4}\t{row.warmFar:F4}"))));
            if (!calibrate)
                Require(comparisons[0].warmNear > .08f && comparisons[0].warmMiddle > .035f &&
                    comparisons[0].warmMiddle > comparisons[2].warmMiddle + .015f,
                    "The released lantern glow was too faint on the native floor.");
            report.roomLanternCamera = camera.name;
            report.roomLanternFloor = floor.collider.name;
            report.roomLanternRendered = true;
            Stage($"Compared the glow on {floor.collider.name} using {camera.name}.");

            Color[] Record(string name, bool enabled, float brightness, float radius)
            {
                light.intensity = brightness;
                light.range = radius;
                light.enabled = enabled;
                camera.Render();
                RenderTexture.active = target;
                frame.ReadPixels(new Rect(0, 0, frame.width, frame.height), 0, 0);
                File.WriteAllBytes(Path.Combine(output, name + ".png"), frame.EncodeToPNG());
                return samples.Select(point => frame.GetPixelBilinear(point.x, point.y)).ToArray();
            }
        }
        finally
        {
            light.enabled = lightState;
            light.intensity = intensity;
            light.range = range;
            if (torch) torch.enabled = torchState;
            camera.transform.SetPositionAndRotation(originalPosition, originalRotation);
            camera.targetTexture = oldTarget;
            RenderTexture.active = oldActive;
            RenderTexture.ReleaseTemporary(target);
            UnityEngine.Object.Destroy(frame);
        }
    }

    private static RoomLightResult Reds(string label, float intensity, float radius, Color[] on, Color[] off)
    {
        return new RoomLightResult
        {
            variant = label, intensity = intensity, radius = radius,
            warmNear = on[0].r - off[0].r,
            warmMiddle = on[1].r - off[1].r,
            warmFar = on[2].r - off[2].r
        };
    }

    private void CaptureTextureFrames(List<GameObject> instances, Mesh beeRestMesh)
    {
        const int layer = 30;
        const int size = 512;
        var names = new[] { "honey-tin", "hive-radio", "honeycomb-lantern", "snow-globe", "boo-bee" };
        bool baseline = Environment.GetCommandLineArgs().Contains("-boobees-texture-baseline");
        var sizes = new List<string>();
        var cameraObject = new GameObject("Boobees texture comparison camera");
        var lightObject = new GameObject("Boobees texture comparison light");
        var target = RenderTexture.GetTemporary(size, size, 24, RenderTextureFormat.ARGB32);
        var frame = new Texture2D(size, size, TextureFormat.RGB24, false);
        RenderTexture previous = RenderTexture.active;
        var ambientMode = RenderSettings.ambientMode;
        Color ambientLight = RenderSettings.ambientLight;
        Vector3 sceneOrigin = new Vector3(195f, 260f, 180f);
        try
        {
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.30f, .28f, .26f);
            var camera = cameraObject.AddComponent<Camera>();
            camera.enabled = false;
            camera.allowHDR = false;
            camera.cullingMask = 1 << layer;
            camera.backgroundColor = new Color(.16f, .14f, .12f);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.orthographic = true;
            camera.targetTexture = target;
            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = .8f;
            light.cullingMask = 1 << layer;
            light.transform.rotation = Quaternion.Euler(29f, 25f, 0f);

            for (int i = 0; i < instances.Count; i++)
            {
                GameObject prop = instances[i];
                var display = UnityEngine.Object.Instantiate(prop.transform.Find("Boobees Visuals").gameObject);
                try
                {
                    display.transform.SetPositionAndRotation(sceneOrigin, Quaternion.identity);
                    bool bee = prop.name.Contains("Cast Iron");
                    if (bee) display.GetComponentInChildren<MeshFilter>().sharedMesh = beeRestMesh;
                    var meshes = display.GetComponentsInChildren<MeshRenderer>();
                    var textured = meshes.SelectMany(mesh => mesh.sharedMaterials)
                        .Where(material => material.IsKeywordEnabled("_NORMALMAP")).Distinct().Single();
                    var keys = new List<string> { "_MainTex", "_BumpMap", "_MetallicGlossMap" };
                    if (prop.name.Contains("Honeycomb Lantern")) keys.Add("_EmissionMap");
                    foreach (string key in keys)
                    {
                        Texture map = textured.GetTexture(key);
                        int expected = baseline || (bee && (key == "_MainTex" || key == "_BumpMap")) ? 2048 : 1024;
                        Require(map != null && map.width == expected && map.height == expected,
                            $"Unexpected texture size on {prop.name}, {key}: {map?.width} x {map?.height}.");
                        sizes.Add($"{names[i]} {key} {map.width}x{map.height}");
                    }

                    Bounds bounds = meshes[0].bounds;
                    foreach (var mesh in meshes)
                    {
                        mesh.gameObject.layer = layer;
                        bounds.Encapsulate(mesh.bounds);
                    }
                    float span = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
                    camera.orthographicSize = span * .59f;
                    camera.transform.position = bounds.center + new Vector3(.35f, .17f, -1.2f) * span * 2.5f;
                    camera.transform.LookAt(bounds.center);
                    camera.Render();
                    RenderTexture.active = target;
                    frame.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                    File.WriteAllBytes(Path.Combine(output, names[i] + ".png"), frame.EncodeToPNG());
                }
                finally
                {
                    display.SetActive(false);
                    UnityEngine.Object.Destroy(display);
                }
            }
            Require(sizes.Count == 16, "Expected tradeoffs for all 16 game texture maps.");
            report.textureDimensions = sizes.ToArray();
            report.textureFramesCaptured = true;
            Stage("Captured all five props from the same controlled camera and checked the 16 loaded map sizes.");
        }
        finally
        {
            RenderSettings.ambientMode = ambientMode;
            RenderSettings.ambientLight = ambientLight;
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
            UnityEngine.Object.Destroy(frame);
            UnityEngine.Object.Destroy(cameraObject);
            UnityEngine.Object.Destroy(lightObject);
        }
    }

    private void CheckLanternGlow(GameObject lantern)
    {
        const int layer = 30;
        const int size = 384;
        var light = lantern.GetComponentsInChildren<Light>().Single(source => source.name == "Boobees Lantern Glow");
        Require(light.isActiveAndEnabled && light.type == LightType.Point && light.shadows == LightShadows.None &&
            light.range >= 1.6f && light.range <= 1.75f && light.intensity >= 2.5f && light.intensity <= 3.25f &&
            light.color.r > light.color.g && light.color.g > light.color.b, "The lantern's light is not local and warm.");

        var visuals = lantern.transform.Find("Boobees Visuals").GetComponentsInChildren<MeshRenderer>();
        var emission = visuals.SelectMany(renderer => renderer.sharedMaterials)
            .FirstOrDefault(material => material.IsKeywordEnabled("_EMISSION") && material.GetTexture("_EmissionMap"));
        Require(emission != null, "The honeycomb panes have no emission map.");
        Color tint = emission.GetColor("_EmissionColor");
        Require(tint.r > tint.g && tint.g > tint.b, "The honeycomb emission is not warm.");

        var cameraObject = new GameObject("Boobees lantern test camera");
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        var floorMaterial = new Material(Shader.Find("Standard")) { color = new Color(.48f, .48f, .48f) };
        floorMaterial.SetFloat("_Glossiness", 0);
        var target = RenderTexture.GetTemporary(size, size, 24);
        var frame = new Texture2D(size, size, TextureFormat.RGB24, false);
        RenderTexture previous = RenderTexture.active;
        var priorLayers = visuals.Select(renderer => renderer.gameObject.layer).ToArray();
        try
        {
            foreach (var renderer in visuals) renderer.gameObject.layer = layer;
            Vector3 center = lantern.transform.Find("Boobees Visuals").position;
            floor.layer = layer;
            floor.transform.position = center + Vector3.down * .205f;
            floor.transform.localScale = new Vector3(4f, .05f, 4f);
            floor.GetComponent<Renderer>().sharedMaterial = floorMaterial;
            floor.GetComponent<Collider>().enabled = false;
            var camera = cameraObject.AddComponent<Camera>();
            camera.enabled = false;
            camera.allowHDR = false;
            camera.cullingMask = 1 << layer;
            camera.backgroundColor = new Color(.030f, .026f, .024f);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.fieldOfView = 52f;
            camera.transform.position = center + new Vector3(.45f, .68f, -1.55f);
            camera.transform.LookAt(center + new Vector3(.2f, -.05f, 0f));
            camera.targetTexture = target;
            Vector3 near = camera.WorldToViewportPoint(center + new Vector3(.22f, -.18f, -.13f));
            Vector3 middle = camera.WorldToViewportPoint(center + new Vector3(.36f, -.18f, -.16f));
            Vector3 far = camera.WorldToViewportPoint(center + new Vector3(.82f, -.18f, 1.60f));
            Require(near.x > 0f && near.x < 1f && near.y > 0f && near.y < 1f &&
                    far.x > 0f && far.x < 1f && far.y > 0f && far.y < 1f, "Light test samples are outside the camera.");
            light.enabled = false;
            Render();
            Color nearUnlit = frame.GetPixelBilinear(near.x, near.y);
            Color middleUnlit = frame.GetPixelBilinear(middle.x, middle.y);
            Color farUnlit = frame.GetPixelBilinear(far.x, far.y);
            File.WriteAllBytes(Path.Combine(output, "lantern-point-off.png"), frame.EncodeToPNG());

            light.enabled = true;
            Render();
            Color nearChange = frame.GetPixelBilinear(near.x, near.y) - nearUnlit;
            Color middleChange = frame.GetPixelBilinear(middle.x, middle.y) - middleUnlit;
            Color farChange = frame.GetPixelBilinear(far.x, far.y) - farUnlit;
            report.lanternNearRedDelta = nearChange.r;
            report.lanternNearGreenDelta = nearChange.g;
            report.lanternNearBlueDelta = nearChange.b;
            report.lanternMiddleRedDelta = middleChange.r;
            report.lanternFarRedDelta = farChange.r;
            report.lanternRangeMeters = light.range;
            File.WriteAllBytes(Path.Combine(output, "lantern-point-on.png"), frame.EncodeToPNG());
            Require(nearChange.r > .02f && nearChange.r > nearChange.g && nearChange.g > nearChange.b &&
                nearChange.r > middleChange.r && middleChange.r > .008f && Mathf.Abs(farChange.r) < .008f,
                $"Unexpected lighting deltas {nearChange} near, {middleChange} at medium distance and {farChange} far.");
            report.lanternGlowVerified = true;
            Stage("Rendered the lantern's warm light on a nearby surface and checked that it falls off outside its range.");

            void Render()
            {
                camera.Render();
                RenderTexture.active = target;
                frame.ReadPixels(new Rect(0, 0, size, size), 0, 0);
            }
        }
        finally
        {
            light.enabled = true;
            for (int i = 0; i < visuals.Length; i++) visuals[i].gameObject.layer = priorLayers[i];
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
            UnityEngine.Object.Destroy(frame);
            UnityEngine.Object.Destroy(floorMaterial);
            UnityEngine.Object.Destroy(floor);
            UnityEngine.Object.Destroy(cameraObject);
        }
    }

    private IEnumerator CheckGameplaySway(GameObject bee, Mesh original, PhysGrabber grabber,
        System.Reflection.FieldInfo value, System.Reflection.MethodInfo breakEvent)
    {
        var body = bee.GetComponent<Rigidbody>();
        var grab = bee.GetComponent<PhysGrabObject>();
        var filter = bee.transform.Find("Boobees Visuals").GetComponentInChildren<MeshFilter>();
        Vector3[] rest = original.vertices;
        Vector3 start = grabber.transform.position + Vector3.up * 24f;
        grab.OverrideKinematic(0f);
        body.useGravity = false;
        body.position = start;
        body.rotation = Quaternion.identity;
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.constraints = RigidbodyConstraints.FreezeRotation;
        yield return new WaitForSeconds(.9f);
        Require(Amplitude(filter, rest) == 0f, "The statue did not settle before the gameplay sway test.");

        Transform point = grabber.physGrabPoint;
        Transform oldParent = point.parent;
        Vector3 oldPosition = point.localPosition;
        Quaternion oldRotation = point.localRotation;
        point.SetParent(bee.transform, false);
        point.localPosition = body.centerOfMass;
        grabber.physGrabPointPullerPosition = point.position;
        BeginFixtureHold(grabber, grab);
        yield return new WaitForSeconds(.2f);
        Require(Amplitude(filter, rest) < .001f, "A steady grab animated the statue.");
        Vector3 beforeJerk = body.position;
        grabber.physGrabPointPullerPosition += Vector3.right * .55f;
        float end = Time.time + .4f;
        while (Time.time < end)
        {
            yield return null;
            report.swayGameplayGrabPeakMeters = Mathf.Max(report.swayGameplayGrabPeakMeters, Amplitude(filter, rest));
            report.swayGrabTravelMeters = Mathf.Max(report.swayGrabTravelMeters, Vector3.Distance(body.position, beforeJerk));
        }
        EndFixtureHold(grabber, grab);
        point.SetParent(oldParent, false);
        point.localPosition = oldPosition;
        point.localRotation = oldRotation;

        grab.OverrideKinematic(4f);
        yield return new WaitForSeconds(.85f);
        Require(Amplitude(filter, rest) == 0f, "The statue did not settle before the damage event.");
        var valuable = bee.GetComponent<ValuableObject>();
        var detector = bee.GetComponent<PhysGrabObjectImpactDetector>();
        Vector3 contact = bee.transform.Find("Boobees Visuals").TransformPoint(new Vector3(.2f, .1f, -.45f));
        breakEvent.Invoke(detector, new object[] { 0f, contact, 1, false, default(PhotonMessageInfo) });
        yield return new WaitForSeconds(.15f);
        Require(Amplitude(filter, rest) == 0f, "A no-loss RPC animated the statue.");
        float before = (float)value.GetValue(valuable);
        Vector3 fixedPosition = body.position;
        breakEvent.Invoke(detector, new object[] { 25f, contact, 1, true, default(PhotonMessageInfo) });
        Require((float)value.GetValue(valuable) < before, "The fixture did not apply real durability loss.");
        end = Time.time + .45f;
        while (Time.time < end)
        {
            yield return null;
            Require(Vector3.Distance(body.position, fixedPosition) < .001f, "The damage RPC moved the fixture.");
            report.swayGameplayDamagePeakMeters = Mathf.Max(report.swayGameplayDamagePeakMeters, Amplitude(filter, rest));
        }
        yield return new WaitForSeconds(.45f);
        Require(Amplitude(filter, rest) == 0f, "The statue did not settle after gameplay damage.");
        Stage(FormattableString.Invariant($"Native grab travel {report.swayGrabTravelMeters:F5} m, visual peak {report.swayGameplayGrabPeakMeters:F5} m. Durability RPC visual peak {report.swayGameplayDamagePeakMeters:F5} m."));
        Require(report.swayGrabTravelMeters >= .04f, "The game's grab spring did not move the fixture.");
        if (!Environment.GetCommandLineArgs().Contains("-boobees-sway-baseline"))
        {
            Require(report.swayGameplayGrabPeakMeters >= .055f && report.swayGameplayGrabPeakMeters <= .082f,
                "The gameplay grab sway did not reach its amplified range.");
            Require(report.swayGameplayDamagePeakMeters >= .041f && report.swayGameplayDamagePeakMeters <= .082f,
                "The gameplay durability hit did not reach its amplified range.");
        }
    }

    private IEnumerator CheckBeeSway(GameObject bee, Mesh original)
    {
        var body = bee.GetComponent<Rigidbody>();
        var grab = bee.GetComponent<PhysGrabObject>();
        Require(bee.GetComponents<MonoBehaviour>().Any(component => component.GetType().Name == "BooBeeSway"),
            "The native spawned statue has no sway component.");
        var filter = bee.transform.Find("Boobees Visuals").GetComponentInChildren<MeshFilter>();
        Require(original != null, "The resting statue mesh was not captured at spawn.");
        Vector3[] rest = original.vertices;
        var home = new Vector3(180f, 260f, 180f);
        Stage($"Setting up controlled statue motion (native isKinematic={body.isKinematic}).");
        grab.OverrideKinematic(5f);
        body.useGravity = false;
        body.position = home;
        body.rotation = Quaternion.identity;
        yield return new WaitForSeconds(.8f);
        Require(Amplitude(filter, rest) == 0f, "The statue did not settle at the test site.");

        for (int i = 0; i < 12; i++)
        {
            body.MovePosition(body.position + Vector3.up * (.0008f * Mathf.Min(i + 1, 6)));
            yield return new WaitForFixedUpdate();
            yield return null;
            Require(Amplitude(filter, rest) == 0f, "A slow carry animated the statue.");
        }
        for (int i = 0; i < 5; i++) yield return new WaitForFixedUpdate();
        report.swaySlowCarryStaysStill = true;

        for (int i = 0; i < 8; i++)
        {
            Require(body.isKinematic, "The game overrode the scripted kinematic carry.");
            body.MovePosition(body.position + Vector3.up * (.12f * Time.fixedDeltaTime / .02f));
            yield return new WaitForFixedUpdate();
            yield return null;
            report.swayJerkPeakMeters = Mathf.Max(report.swayJerkPeakMeters, Amplitude(filter, rest));
        }
        Require(report.swayJerkPeakMeters >= .006f && report.swayJerkPeakMeters <= .082f,
            $"Unexpected sway after a jerk: {report.swayJerkPeakMeters:F4} m");
        Stage(FormattableString.Invariant($"Kinematic jerk peak: {report.swayJerkPeakMeters:F5} m."));
        Require(filter.sharedMesh != original && original.vertices.SequenceEqual(rest),
            "Sway mutated the shared mesh used by other instances.");
        report.swayPerInstanceMesh = true;
        yield return new WaitForSeconds(.8f);
        yield return null;
        float jerkResidual = Amplitude(filter, rest);
        Require(jerkResidual == 0f, $"The sheet did not settle after the jerk: {jerkResidual:F7} m.");

        grab.OverrideKinematic(0f);
        body.constraints = RigidbodyConstraints.FreezeRotation;
        for (int i = 0; i < 5; i++) yield return new WaitForFixedUpdate();
        body.linearVelocity = Vector3.up * 5f;
        for (int i = 0; i < 8; i++)
        {
            yield return new WaitForFixedUpdate();
            yield return null;
            report.swayDynamicJerkPeakMeters = Mathf.Max(report.swayDynamicJerkPeakMeters, Amplitude(filter, rest));
        }
        Require(report.swayDynamicJerkPeakMeters >= .006f && report.swayDynamicJerkPeakMeters <= .082f,
            $"Unexpected sway on a dynamic rigidbody jerk: {report.swayDynamicJerkPeakMeters:F4} m");
        Stage(FormattableString.Invariant($"Dynamic jerk peak: {report.swayDynamicJerkPeakMeters:F5} m."));
        body.constraints = RigidbodyConstraints.FreezeAll;
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.position = home;
        yield return new WaitForSeconds(.8f);
        yield return null;
        float residual = Amplitude(filter, rest);
        Require(residual == 0f, $"The sheet did not settle after the dynamic jerk: {residual:F7} m.");
        for (int i = 0; i < 5; i++) yield return new WaitForFixedUpdate();
        var colliders = bee.transform.Find("Boobees Hitboxes").GetComponentsInChildren<Collider>();
        Bounds[] beforeImpact = colliders.Select(c => c.bounds).ToArray();
        CaptureBeePose(filter, "bee-rest.png");

        var striker = new GameObject("Boobees test impactor");
        striker.transform.position = filter.transform.position + new Vector3(.16f, .15f, -1.24f);
        striker.AddComponent<SphereCollider>().radius = .14f;
        var strikerBody = striker.AddComponent<Rigidbody>();
        strikerBody.useGravity = false;
        strikerBody.mass = 8f;
        strikerBody.linearVelocity = Vector3.forward * 5f;
        float capturedPeak = 0f;
        for (int i = 0; i < 27; i++)
        {
            yield return new WaitForFixedUpdate();
            yield return null;
            float pose = Amplitude(filter, rest);
            report.swayCollisionPeakMeters = Mathf.Max(report.swayCollisionPeakMeters, pose);
            if (pose > capturedPeak + .002f)
            {
                CaptureBeePose(filter, "bee-impact.png");
                capturedPeak = pose;
            }
            Require(Vector3.Distance(body.position, home) < .0001f && body.linearVelocity.sqrMagnitude < .000001f,
                "The impact fixture itself moved.");
            for (int j = 0; j < colliders.Length; j++)
                Require(colliders[j].bounds == beforeImpact[j], "Sway changed a collider bound during impact.");
        }
        UnityEngine.Object.Destroy(striker);
        Require(report.swayCollisionPeakMeters >= .055f && report.swayCollisionPeakMeters <= .082f,
            $"Unexpected sway after a PhysX contact: {report.swayCollisionPeakMeters:F4} m");
        yield return new WaitForSeconds(.4f);
        Require(Amplitude(filter, rest) == 0f, "The sheet did not settle after the impact.");
        report.swayDynamicCollision = true;
        report.swayRestored = true;
        report.swayColliderBoundsUnchanged = true;
        Stage("Validated localized visual sway from a sharp carry and a PhysX contact, with static collider bounds.");
    }

    private static float Amplitude(MeshFilter filter, Vector3[] rest)
    {
        Vector3[] points = filter.sharedMesh.vertices;
        float peak = 0f;
        for (int i = 0; i < points.Length; i++)
        {
            Vector3 difference = points[i] - rest[i];
            if (difference.sqrMagnitude == 0f) continue;
            Require(difference.x == 0f && difference.z == 0f && Mathf.Abs(rest[i].x) < .43f &&
                rest[i].y > -.17f && rest[i].y < .47f && rest[i].z < -.19f,
                "A vertex outside the front drapery moved.");
            peak = Mathf.Max(peak, Mathf.Abs(difference.y));
        }
        return peak;
    }

    private void CaptureBeePose(MeshFilter filter, string file)
    {
        const int visualLayer = 30;
        const int size = 384;
        var part = filter.gameObject;
        int originalLayer = part.layer;
        var cameraObject = new GameObject("Boobees pose camera");
        var lightObject = new GameObject("Boobees pose light");
        var target = RenderTexture.GetTemporary(size, size, 24);
        var frame = new Texture2D(size, size, TextureFormat.RGB24, false);
        RenderTexture previous = RenderTexture.active;
        try
        {
            part.layer = visualLayer;
            var camera = cameraObject.AddComponent<Camera>();
            camera.enabled = false;
            camera.cullingMask = 1 << visualLayer;
            camera.backgroundColor = new Color(.16f, .135f, .115f);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.fieldOfView = 31f;
            camera.transform.position = part.transform.position + new Vector3(1.05f, .24f, -3.7f);
            camera.transform.LookAt(part.transform.position);
            camera.targetTexture = target;
            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.5f;
            light.cullingMask = 1 << visualLayer;
            light.transform.rotation = Quaternion.Euler(34f, 19f, 0f);
            camera.Render();
            RenderTexture.active = target;
            frame.ReadPixels(new Rect(0, 0, size, size), 0, 0);
            File.WriteAllBytes(Path.Combine(output, file), frame.EncodeToPNG());
        }
        finally
        {
            part.layer = originalLayer;
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
            UnityEngine.Object.Destroy(frame);
            UnityEngine.Object.Destroy(cameraObject);
            UnityEngine.Object.Destroy(lightObject);
        }
    }

    private void Stage(string text) => File.AppendAllText(Path.Combine(output, "stages.txt"), text + "\n");

    private static void BeginFixtureHold(PhysGrabber holder, PhysGrabObject target)
    {
        holder.grabbed = true;
        holder.grabbedObjectTransform = target.transform;
        AccessTools.Field(typeof(PhysGrabber), "grabbedPhysGrabObject").SetValue(holder, target);
        AccessTools.Field(typeof(PhysGrabber), "grabbedObject").SetValue(holder, target.GetComponent<Rigidbody>());
        target.GrabStarted(holder);
    }

    private static void EndFixtureHold(PhysGrabber holder, PhysGrabObject target)
    {
        target.GrabEnded(holder);
        holder.grabbed = false;
        holder.grabbedObjectTransform = null;
        AccessTools.Field(typeof(PhysGrabber), "grabbedPhysGrabObject").SetValue(holder, null);
        AccessTools.Field(typeof(PhysGrabber), "grabbedObject").SetValue(holder, null);
    }

    private static void VerifyIsolation()
    {
        string root = Path.GetFullPath(Paths.GameRootPath).TrimEnd(Path.DirectorySeparatorChar);
        string expected = Path.Combine(root, "userdata");
        string[] receipt = File.ReadAllLines(Path.Combine(root, "isolation-preloader.txt"));
        Require(receipt.Contains("version=2") &&
                receipt.Contains("pid=" + Process.GetCurrentProcess().Id) &&
                receipt.Contains("root=" + root) && receipt.Contains("persistentDataPath=" + expected) &&
                receipt.Contains("core=UnityEngine.CoreModule") && receipt.Contains("playerPrefs=13") &&
                string.Equals(Path.GetFullPath(Application.persistentDataPath), expected, StringComparison.OrdinalIgnoreCase),
                "Unity save path / PlayerPrefs isolation did not load; test aborted.");
    }

    private static void Require(bool condition, string problem)
    {
        if (!condition) throw new InvalidOperationException(problem);
    }

    [Serializable]
    private sealed class Report
    {
        public bool success, radioStarts, radioStops, radioRestarts, radioPlaysOnce, noLossSilent, damageStarts;
        public bool swaySlowCarryStaysStill, swayPerInstanceMesh, swayDynamicCollision, swayRestored, swayColliderBoundsUnchanged;
        public float swayJerkPeakMeters, swayDynamicJerkPeakMeters, swayCollisionPeakMeters;
        public float swayGameplayGrabPeakMeters, swayGrabTravelMeters, swayGameplayDamagePeakMeters;
        public bool lanternGlowVerified;
        public float lanternRangeMeters, lanternNearRedDelta, lanternNearGreenDelta, lanternNearBlueDelta;
        public float lanternMiddleRedDelta, lanternFarRedDelta;
        public bool roomLanternRendered;
        public string roomLanternCamera, roomLanternFloor;
        public bool textureFramesCaptured;
        public string[] textureDimensions;
        public float radioClipSeconds, beeClipSeconds, beeSourceVolume;
        public string gameVersion, unityVersion;
        public PropResult[] props;
    }

    [Serializable]
    private sealed class RoomLightResult
    {
        public string variant;
        public float intensity, radius, warmNear, warmMiddle, warmFar;
    }

    [Serializable]
    private sealed class PropResult
    {
        public string name, volumeType;
        public int triangles, colliders, convexHulls, sampledVertices;
        public float mass, renderWidth, colliderWidth, roomWidth, meanVertexOverhang, maxVertexOverhang;
    }
}
