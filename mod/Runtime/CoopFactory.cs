using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Photon.Pun;
using REPOLib.Modules;
using UnityEngine;
using UnityEngine.AI;

namespace BoobeesValuables
{
    internal static class CoopFactory
    {
        internal static AudioClip? PillowTrack { get; private set; }
        private static PrefabRef? photoPrefab;
        private static Bounds photoClearance;
        private static PropModel? popBeeModel;

        internal static int Register(string assets, Transform staging)
        {
            string folder = Path.Combine(assets,"coop");
            string path = Path.Combine(folder,"catalog.json");
            if (!File.Exists(path)) return 0;
            var catalog = CoopCatalog.Parse(File.ReadAllText(path));
            // Production voice is loudness-matched to the Boo-Bee before playback.
            PillowTrack = WaveAsset.LoadMonoPcm(Path.Combine(folder,"yamete-kudasai.wav"));
            CoopAudio.Load(folder);
            popBeeModel = PropModel.Load(Path.Combine(folder,"pop-bee"),false);
            GameObject native = Resources.Load<GameObject>("valuables/03 medium/valuable manor trophy");
            if (!native) throw new InvalidDataException("Native trophy template is missing.");
            var staged = new List<GameObject>();
            foreach (CoopAsset asset in catalog.items)
            {
                if (!Enum.TryParse(asset.kind,out CoopKind kind) || !Enum.TryParse(asset.volume,out ValuableVolume.Type volume))
                    throw new InvalidDataException("Invalid coop item type: "+asset.id);
                PropModel model = PropModel.Load(Path.Combine(folder,asset.id),false);
                var prefab = BasePrefab(native,staging,asset.name,volume,out int layer);
                model.AddTo(prefab.transform,prefab.layer);
                var hitboxes = new GameObject("Boobees Hitboxes") { layer=layer };
                hitboxes.transform.SetParent(prefab.transform,false);
                foreach (CoopShape shape in asset.colliders) AttachShape(hitboxes.transform,shape,layer);
                if (asset.colliders.Length < 2) throw new InvalidDataException("Missing fitted compound hitboxes for "+asset.id);
                Vector3 offset = PropPlacement.Align(prefab.transform,model.Size,volume,out Bounds bounds);
                Vector3 massCenter = PropColliders.LocalMassCenter(asset.id, asset.massCenter);
                ConfigureBounds(prefab, bounds, offset + asset.massCenter, offset + massCenter);
                var valuable = prefab.GetComponent<ValuableObject>();
                CoopValue.SetRange(valuable,asset.minValue,asset.maxValue);
                var physics=UnityEngine.Object.Instantiate(valuable.physAttributePreset); physics.mass=asset.mass;
                valuable.physAttributePreset=physics; prefab.GetComponent<Rigidbody>().mass=asset.mass;
                var coop = prefab.AddComponent<CoopValuable>(); coop.Kind=kind;
                coop.PrintSocket=asset.cameraFront?.printSocket ?? new Vector3(0,.025f-model.Size.y*.42f,-model.Size.z*.5f);
                ConfigureSpecial(prefab,coop,asset,layer);
                var feedback=prefab.AddComponent<CoopFeedback>();
                feedback.ModelSize=model.Size;
                feedback.CameraFront=asset.cameraFront;
                staged.Add(prefab);
            }
            GameObject photo = MakePhoto(native,staging);
            photoPrefab = NetworkPrefabs.RegisterNetworkPrefab("Boobees Instant Photo",photo);
            if (photoPrefab == null) throw new InvalidOperationException("Could not register networked photo.");
            foreach (GameObject prefab in staged)
                if (Valuables.RegisterValuable(prefab,new List<string>{"Valuables - Generic"})==null)
                    throw new InvalidOperationException("Could not register "+prefab.name);
            return staged.Count;
        }

        private static GameObject BasePrefab(GameObject native,Transform staging,string name,ValuableVolume.Type volume,out int layer)
        {
            var prefab = UnityEngine.Object.Instantiate(native,staging,false); prefab.name=name;
            prefab.transform.localPosition=Vector3.zero; prefab.transform.localRotation=Quaternion.identity; prefab.transform.localScale=Vector3.one;
            var colliders = prefab.GetComponentsInChildren<Collider>(true).Where(c=>c.CompareTag("Phys Grab Object")).ToArray();
            if (colliders.Length==0) throw new InvalidDataException("Native template has no grab colliders.");
            layer=colliders[0].gameObject.layer;
            foreach (Collider collider in colliders) UnityEngine.Object.DestroyImmediate(collider);
            foreach (var identity in prefab.GetComponentsInChildren<PhysGrabObjectCollider>(true)) UnityEngine.Object.DestroyImmediate(identity);
            foreach (Renderer renderer in prefab.GetComponentsInChildren<Renderer>(true))
                if(renderer is MeshRenderer || renderer is SkinnedMeshRenderer)renderer.enabled=false;
            var obstacle=prefab.GetComponent<NavMeshObstacle>(); if(obstacle) UnityEngine.Object.DestroyImmediate(obstacle);
            prefab.GetComponent<PhysGrabObject>().colliders.Clear(); prefab.GetComponent<ValuableObject>().volumeType=volume;
            return prefab;
        }

        private static void ConfigureBounds(GameObject prefab, Bounds bounds, Vector3 impactCenter, Vector3 massCenter)
        {
            var area=prefab.GetComponent<RoomVolumeCheck>(); area.CheckPosition=bounds.center; area.currentSize=bounds.size+new Vector3(.011f,.011f,.016f);
            prefab.GetComponent<Rigidbody>().centerOfMass=massCenter;
            foreach ((string name, Vector3 position) in new[] { ("ForceCenterPoint", impactCenter), ("Center of Mass", massCenter) })
            {
                Transform anchor=prefab.transform.Find(name);
                if(!anchor) { anchor=new GameObject(name).transform; anchor.SetParent(prefab.transform,false); }
                anchor.localPosition = position;
            }
            prefab.SetActive(true); // Staging parent stays inactive; instances become active when spawned.
        }

        private static void ConfigureSpecial(GameObject prefab,CoopValuable coop,CoopAsset asset,int layer)
        {
            Transform visuals=prefab.transform.Find("Boobees Visuals");
            if(coop.Kind==CoopKind.Box)
            {
                coop.Lid=PivotPart(visuals,"Lid","Lid Pivot",asset.lidHinge);
                var bee=new GameObject("Pop Bee"); bee.transform.SetParent(visuals,false);
                bee.transform.localPosition=asset.beeOrigin;
                popBeeModel!.AddTo(bee.transform,prefab.layer);
                bee.transform.Find("Boobees Visuals").localPosition=-asset.beeSocket;
                coop.PopBee=bee.transform; coop.PopTravel=asset.popTravel; coop.SpringClosedScale=asset.springClosedScale;
                coop.Spring=PivotPart(visuals,"Spring Mesh","Spring",asset.springOrigin);
                coop.Spring.localScale=new Vector3(asset.springRadialScale,1,asset.springRadialScale);
                foreach(CoopShape shape in asset.colliders.Where(s=>s.part=="Lid"))
                    prefab.transform.Find("Boobees Hitboxes/"+shape.name).SetParent(coop.Lid,true);
            }
            if(coop.Kind==CoopKind.Bidons)
            {
                if(asset.cups.Length!=2) throw new InvalidDataException("Two measured open cup interiors are required.");
                coop.Cups=asset.cups.Select((cup,i)=>
                {
                    var obj=new GameObject("Boobees honey "+i) {layer=prefab.layer}; obj.transform.SetParent(visuals,false); obj.transform.localPosition=cup.bottom;
                    obj.transform.localScale=new Vector3(cup.xScale,1,1);
                    obj.AddComponent<MeshFilter>(); var renderer=obj.AddComponent<MeshRenderer>();
                    var material=new Material(Shader.Find("Standard")) {name="Boobees honey",color=new Color(.5f,.2f,.015f)};
                    material.SetFloat("_Glossiness",.92f); material.SetFloat("_Metallic",.02f); renderer.sharedMaterial=material;
                    var liquid=obj.AddComponent<BooLiquidVolume>(); liquid.Radius=cup.radius; liquid.Height=cup.height; return liquid;
                }).ToArray();
            }
            if(coop.Kind==CoopKind.Throne)
            {
                var nativeBall=Resources.Load<GameObject>("valuables/02 small/valuable museum cube ball");
                if(!nativeBall || !nativeBall.GetComponent<ValuableCubeBall>()) throw new InvalidDataException("Native Cube Ball template is missing.");
                var ball=prefab.AddComponent<ValuableCubeBall>(); ball.bounceSound=nativeBall.GetComponent<ValuableCubeBall>().bounceSound;
                var elastic=new PhysicsMaterial("Boobees elastic vinyl") {bounciness=.68f,dynamicFriction=.55f,staticFriction=.65f,bounceCombine=PhysicsMaterialCombine.Maximum};
                foreach(Collider collider in prefab.transform.Find("Boobees Hitboxes").GetComponentsInChildren<Collider>(true)) collider.sharedMaterial=elastic;
            }
            if(coop.Kind==CoopKind.Pillow)
            {
                prefab.AddComponent<PillowFlex>();
                prefab.AddComponent<BooBeeSway>().UsePillowProfile();
            }
        }

        private static Transform RequirePart(Transform parent,string name)
        {
            var result=parent.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name==name);
            if(!result) throw new InvalidDataException("Missing animated part: "+name); return result!;
        }

        private static Transform PivotPart(Transform visuals,string meshName,string pivotName,Vector3 position)
        {
            Transform mesh=RequirePart(visuals,meshName);
            var pivot=new GameObject(pivotName).transform; pivot.SetParent(visuals,false); pivot.localPosition=position;
            mesh.SetParent(pivot,true); return pivot;
        }

        private static void AttachShape(Transform parent,CoopShape shape,int layer)
        {
            var obj=new GameObject(shape.name) {layer=layer,tag="Phys Grab Object"}; obj.transform.SetParent(parent,false);
            obj.transform.localPosition=shape.position; obj.transform.localRotation=Quaternion.Euler(shape.rotation);
            switch(shape.type)
            {
                case "box": var box=obj.AddComponent<BoxCollider>(); box.size=shape.size; break;
                case "sphere": obj.AddComponent<SphereCollider>().radius=shape.radius; break;
                case "capsule": var capsule=obj.AddComponent<CapsuleCollider>(); capsule.radius=shape.radius; capsule.height=shape.height; capsule.direction=shape.direction; break;
                case "hull":
                    if(shape.vertices.Length<4 || shape.triangles.Length<12) throw new InvalidDataException("Invalid convex hitbox "+shape.name);
                    var mesh=new Mesh {name=shape.name,vertices=shape.vertices,triangles=shape.triangles}; mesh.RecalculateBounds();
                    var hull=obj.AddComponent<MeshCollider>(); hull.sharedMesh=mesh; hull.convex=true; break;
                default: throw new InvalidDataException("Invalid fitted hitbox shape: "+shape.type);
            }
            obj.GetComponent<Collider>().contactOffset=.001f;
            obj.AddComponent<PhysGrabObjectCollider>();
        }

        private static GameObject MakePhoto(GameObject native,Transform staging)
        {
            GameObject photo=BasePrefab(native,staging,"Boobees Instant Photo",ValuableVolume.Type.Small,out int layer);
            var visuals=new GameObject("Boobees Visuals"); visuals.transform.SetParent(photo.transform,false);
            var paper=new GameObject("Photo card"){layer=photo.layer}; paper.transform.SetParent(visuals.transform,false);
            paper.AddComponent<MeshFilter>().sharedMesh=PhotoPaperMesh.Create();
            var renderer=paper.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=new Material(Shader.Find("Standard")){name="Boobees photo print",color=Color.white};
            renderer.sharedMaterial.SetFloat("_Glossiness",.2f);
            var hitboxes=new GameObject("Boobees Hitboxes"); hitboxes.transform.SetParent(photo.transform,false);
            AttachShape(hitboxes.transform,new CoopShape {name="Photo paper",type="box",size=new Vector3(.2f,.24f,.006f)},layer);
            Vector3 offset=PropPlacement.Align(photo.transform,new Vector3(.2f,.24f,.006f),ValuableVolume.Type.Small,out Bounds bounds);
            photoClearance=bounds; photoClearance.Expand(.02f);
            ConfigureBounds(photo,bounds,offset,offset); CoopValue.SetInitialOverride(photo.GetComponent<ValuableObject>(),PhotoBudget.Price);
            var paperPhysics=UnityEngine.Object.Instantiate(photo.GetComponent<ValuableObject>().physAttributePreset);
            paperPhysics.mass=.15f;photo.GetComponent<ValuableObject>().physAttributePreset=paperPhysics;photo.GetComponent<Rigidbody>().mass=.15f;
            photo.GetComponent<Rigidbody>().collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
            photo.AddComponent<BooPhotoCard>().Picture=renderer; return photo;
        }

        internal static bool TryPrint(CoopValuable camera,PlayerAvatar carrier)
        {
            if(photoPrefab==null || !SemiFunc.IsMasterClientOrSingleplayer()) return false;
            Transform visuals=camera.transform.Find("Boobees Visuals");
            Vector3[] offsets={Vector3.zero,Vector3.back*.06f,Vector3.back*.15f,Vector3.up*.1f,Vector3.right*.12f,Vector3.left*.12f};
            foreach(Vector3 offset in offsets)
            {
                Quaternion rotation=camera.transform.rotation*Quaternion.Euler(90,0,0);
                Vector3 center=visuals.TransformPoint(camera.PrintSocket+Vector3.back*(photoClearance.extents.y+.03f)+offset);
                if(Physics.OverlapBox(center,photoClearance.extents,rotation,~0,QueryTriggerInteraction.Ignore).Length>0) continue;
                // Convert the desired paper center to the bottom/back pivot of its native prefab.
                Vector3 point=center-rotation*photoClearance.center;
                GameObject? result=null;
                try
                {
                    byte[] jpeg=AvatarPhoto.Capture(carrier);
                    result=Valuables.SpawnValuable(photoPrefab,point,rotation);
                    if(!result) return false;
                    result!.GetComponent<BooPhotoCard>().Initialize(jpeg);
                    result.GetComponent<BooPhotoCard>().Eject(camera.GetComponent<Rigidbody>().GetPointVelocity(center)-camera.transform.forward*.75f+camera.transform.up*.12f);
                    return true;
                }
                catch
                {
                    if(result) { if(SemiFunc.IsMultiplayer()) PhotonNetwork.Destroy(result); else UnityEngine.Object.Destroy(result); }
                    throw;
                }
            }
            return false;
        }
    }

}
