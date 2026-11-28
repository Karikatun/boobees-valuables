using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using HarmonyLib;
using REPOLib.Modules;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Networking;

namespace BoobeesValuables
{
    [BepInPlugin(Id, "Boobees Valuables", "0.2.16")]
    [BepInDependency("REPOLib", BepInDependency.DependencyFlags.HardDependency)]
    public sealed class BoobeesPlugin : BaseUnityPlugin
    {
        public const string Id = "bzone.boobeesvaluables";
        private const string Trophy = "valuables/03 medium/valuable manor trophy";

        private static readonly Prop[] Catalog =
        {
            new Prop("01-honey-tin", "Boobees Honey Tin",
                "valuables/03 medium/valuable manor kettle", ValuableVolume.Type.Small,1500,2500),
            new Prop("03-hive-radio", "Boobees Hive Radio",
                "valuables/02 small/valuable arctic camera", ValuableVolume.Type.Small,2500,4500),
            new Prop("04-honeycomb-lantern", "Boobees Honeycomb Lantern",
                Trophy, ValuableVolume.Type.Small,1800,3000),
            new Prop("05-boo-globe", "Boobees Snow Globe",
                "valuables/01 tiny/valuable desert snow globe", ValuableVolume.Type.Small,2000,3500),
            new Prop("06-cast-iron-boobee", "Boobees Cast Iron Boo-Bee",
                "valuables/05 wide/valuable wizard griffin statue", ValuableVolume.Type.Wide,8000,14000)
        };

        internal static AudioClip RadioTrack { get; private set; } = null!;
        internal static AudioClip BeeTrack { get; private set; } = null!;
        internal static NetworkedEvent RadioEvent { get; private set; } = null!;
        private Harmony? patches;
        private GameObject? prefabs;

        private IEnumerator Start()
        {
            string assets = Path.Combine(Path.GetDirectoryName(Info.Location)!, "assets");
            string file = Path.Combine(assets, "lisa_ara_ara_normalized_lGdXcjK.mp3");
            using var request = UnityWebRequestMultimedia.GetAudioClip(new Uri(file), AudioType.MPEG);
            yield return request.SendWebRequest();
            if (request.result != UnityWebRequest.Result.Success)
            {
                Logger.LogError("Could not load the local Boo-Bee MP3: " + request.error);
                yield break;
            }
            BeeTrack = DownloadHandlerAudioClip.GetContent(request);
            if (BeeTrack == null || BeeTrack.samples == 0)
            {
                Logger.LogError("Boo-Bee MP3 decoded to an empty clip.");
                yield break;
            }
            RegisterValuables(assets);
        }

        private void RegisterValuables(string assets)
        {
            try
            {
                RadioTrack = WaveAsset.LoadMonoPcm(Path.Combine(assets, "miel-pops-old-radio-full.wav"));
                GameObject trophy = FindTemplate(Trophy);
                var staged = new List<(Prop, GameObject, Vector3, int, float)>();
                prefabs = new GameObject("Boobees valuable prefab templates");
                prefabs.SetActive(false);
                DontDestroyOnLoad(prefabs);
                foreach (Prop prop in Catalog)
                {
                    PropModel model = PropModel.Load(Path.Combine(assets, prop.Asset), prop.Asset == "04-honeycomb-lantern");
                    ValuableObject exemplar = FindTemplate(prop.Presets).GetComponent<ValuableObject>();
                    GameObject prefab = MakePrefab(prop, model, trophy, exemplar, out int colliders);
                    staged.Add((prop, prefab, model.Size, colliders, exemplar.physAttributePreset.mass));
                }

                RadioEvent = new NetworkedEvent(Id + ".RadioState", RadioCue.Receive);
                patches = new Harmony(Id);
                patches.PatchAll(typeof(DamageCuePatch));
                patches.PatchAll(typeof(CoopDamagePatch));

                foreach ((Prop prop, GameObject prefab, Vector3 size, int parts, float mass) in staged)
                {
                    if (Valuables.RegisterValuable(prefab, new List<string> { "Valuables - Generic" }) == null)
                        throw new InvalidOperationException("REPOLib did not register " + prop.Name);
                    Logger.LogInfo($"Registered {prop.Name}: {size.x:F3} x {size.y:F3} x {size.z:F3} m, {parts} hitboxes, mass {mass:F2}, value {prop.MinValue:F0}-{prop.MaxValue:F0}");
                }
                Logger.LogInfo($"Five valuables ready. Radio {RadioTrack.length:F3}s, Boo-Bee {BeeTrack.length:F3}s.");
                int coop = CoopFactory.Register(assets, prefabs.transform);
                if (coop > 0) Logger.LogInfo($"Registered {coop} additional coop valuables and a networked photo.");
            }
            catch (Exception exception)
            {
                Logger.LogError("Boobees registration failed: " + exception);
            }
        }

        private static GameObject FindTemplate(string path)
        {
            var source = Resources.Load<GameObject>(path);
            if (source == null || source.GetComponent<ValuableObject>() == null)
                throw new InvalidOperationException("The game is missing a native valuable template at " + path);
            return source;
        }

        private GameObject MakePrefab(Prop prop, PropModel model, GameObject trophy, ValuableObject exemplar, out int parts)
        {
            var instance = Instantiate(trophy, prefabs!.transform, false);
            instance.name = prop.Name;
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one;

            var valuable = instance.GetComponent<ValuableObject>();
            var grab = instance.GetComponent<PhysGrabObject>();
            var area = instance.GetComponent<RoomVolumeCheck>();
            var rigidbody = instance.GetComponent<Rigidbody>();
            CoopValue.SetRange(valuable,prop.MinValue,prop.MaxValue);
            valuable.physAttributePreset = exemplar.physAttributePreset;
            valuable.durabilityPreset = exemplar.durabilityPreset;
            valuable.audioPreset = exemplar.audioPreset;
            valuable.audioPresetPitch = exemplar.audioPresetPitch;
            valuable.particleColors = exemplar.particleColors;
            valuable.volumeType = prop.Type;
            rigidbody.mass = exemplar.physAttributePreset.mass;

            var oldColliders = instance.GetComponentsInChildren<Collider>(true)
                .Where(c => c.CompareTag("Phys Grab Object")).ToArray();
            if (oldColliders.Length == 0)
                throw new InvalidOperationException("Native trophy has no Phys Grab Object colliders.");
            int physicsLayer = oldColliders[0].gameObject.layer;
            foreach (var collider in oldColliders)
                DestroyImmediate(collider);
            foreach (var identity in instance.GetComponentsInChildren<PhysGrabObjectCollider>(true))
                DestroyImmediate(identity);
            foreach (var renderer in instance.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer is MeshRenderer || renderer is SkinnedMeshRenderer)
                    renderer.enabled = false;
            }

            model.AddTo(instance.transform, instance.layer);
            parts = PropColliders.Attach(prop.Asset, instance.transform, physicsLayer);
            Vector3 modelOffset = PropPlacement.Align(instance.transform, model.Size, prop.Type, out Bounds contentBounds);
            grab.colliders.Clear();
            area.CheckPosition = contentBounds.center;
            area.currentSize = contentBounds.size + new Vector3(.011f, .011f, .016f);
            var obstacle = instance.GetComponent<NavMeshObstacle>();
            if (obstacle != null)
                DestroyImmediate(obstacle);

            var forceCenter = instance.transform.Find("ForceCenterPoint");
            if (forceCenter == null)
            {
                forceCenter = new GameObject("ForceCenterPoint").transform;
                forceCenter.SetParent(instance.transform, false);
            }
            bool castIron = prop.Asset == "06-cast-iron-boobee";
            Vector3 localForceCenter = castIron ? new Vector3(0, -.35f, 0) : Vector3.zero;
            forceCenter.localPosition = modelOffset + localForceCenter;
            // PhysGrabObject reapplies the marker position when the spawned instance wakes up.
            rigidbody.centerOfMass = modelOffset + PropColliders.LocalMassCenter(prop.Asset);
            var massAnchor = instance.transform.Find("Center of Mass");
            if (massAnchor == null)
            {
                massAnchor = new GameObject("Center of Mass").transform;
                massAnchor.SetParent(instance.transform, false);
            }
            massAnchor.localPosition = rigidbody.centerOfMass;
            if (castIron)
            {
                if (model.Size.x > 1.5f || area.currentSize.x > 1.5f)
                    throw new InvalidDataException("The cast-iron statue exceeds its 1.50 m width limit.");
                if (exemplar.physAttributePreset.mass < 3f)
                    throw new InvalidDataException("The native heavy preset is too light for Boobees.");
                instance.AddComponent<DamageCue>();
                instance.AddComponent<BooBeeSway>();
            }
            else if (prop.Asset == "03-hive-radio")
            {
                instance.AddComponent<RadioCue>();
            }
            else if (prop.Asset == "04-honeycomb-lantern")
            {
                AddLanternGlow(instance.transform.Find("Boobees Visuals"));
            }
            instance.SetActive(true);
            return instance;
        }

        private static void AddLanternGlow(Transform lantern)
        {
            var source = new GameObject("Boobees Lantern Glow") { layer = lantern.gameObject.layer };
            source.transform.SetParent(lantern, false);
            source.transform.localPosition = new Vector3(0f, .02f, 0f);

            var light = source.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, .68f, .36f);
            light.intensity = 3f;
            light.range = 1.7f;
            light.renderMode = LightRenderMode.ForcePixel;
            light.shadows = LightShadows.None;
        }

        private readonly struct Prop
        {
            internal readonly string Asset, Name, Presets;
            internal readonly ValuableVolume.Type Type;
            internal readonly float MinValue,MaxValue;
            internal Prop(string asset, string name, string presets, ValuableVolume.Type type,float minimum,float maximum)
            {
                Asset = asset; Name = name; Presets = presets; Type = type;
                MinValue=minimum;MaxValue=maximum;
            }
        }
    }
}
