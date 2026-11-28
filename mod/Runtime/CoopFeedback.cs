using System;
using System.IO;
using UnityEngine;

namespace BoobeesValuables
{
    internal static class CoopAudio
    {
        internal static AudioClip Box = null!, Camera = null!, Pour = null!;
        internal static void Load(string folder)
        {
            Box=WaveAsset.LoadMonoPcm(Path.Combine(folder,"audio","box-pop.wav"));
            Camera=WaveAsset.LoadMonoPcm(Path.Combine(folder,"audio","camera-print.wav"));
            Pour=WaveAsset.LoadMonoPcm(Path.Combine(folder,"audio","honey-pour-loop.wav"));
        }
    }

    public sealed class CoopFeedback : MonoBehaviour
    {
        public Vector3 ModelSize;
        // Unity clones the inactive valuable template when it spawns an item.
        [SerializeReference] internal CoopCameraFront? CameraFront;
        private CoopValuable owner = null!;
        private Transform visuals = null!;
        private Rigidbody? pillowBody;
        private Vector3 restPosition,restScale;
        private AudioSource? cue,pour;
        private Light? flash;
        private MeshRenderer? flashFace;
        private Material? flashMaterial;
        private Mesh? flashMesh;
        private const float FlashDuration=.20f,FlashIntensity=12f,FlashRange=3.2f;
        private const float MaxPourVolume = .4f;
        private double eventSeen=-1000,displayAt=-1000;
        private double nextPourNoiseAt;
        private float reactionAt=-1000,reactionStrength,liquidTotal=2,spillEnergy;
        private static double Now=>SemiFunc.IsMultiplayer()?Photon.Pun.PhotonNetwork.Time:Time.timeAsDouble;

        private void Awake()
        {
            owner=GetComponent<CoopValuable>();visuals=transform.Find("Boobees Visuals");
            restPosition=visuals.localPosition;restScale=visuals.localScale;
            if(owner.Kind==CoopKind.Pillow)pillowBody=GetComponent<Rigidbody>();
            if(owner.Kind==CoopKind.Box || owner.Kind==CoopKind.Camera)
                cue=SpatialAudio.Add(visuals.gameObject,owner.Kind==CoopKind.Box?CoopAudio.Box:CoopAudio.Camera,.55f,14);
            if(owner.Kind==CoopKind.Bidons)
            {
                pour=SpatialAudio.Add(visuals.gameObject,CoopAudio.Pour,0,10);pour.loop=true;
            }
            if(owner.Kind==CoopKind.Camera)
            {
                var bulb=new GameObject("Boobees camera flash"){layer=gameObject.layer};bulb.transform.SetParent(visuals,false);
                Vector3 normal=(CameraFront?.flashNormal ?? new Vector3(-.0148f,.2338f,-1)).normalized;
                Vector3 panel=CameraFront?.flashCenter ?? new Vector3(ModelSize.x*.25f,-ModelSize.y*.20f,-ModelSize.z*.353f);
                bulb.transform.localPosition=panel+normal*.025f;
                flash=bulb.AddComponent<Light>();flash.type=LightType.Point;flash.color=new Color(1,.97f,.92f);flash.range=FlashRange;flash.intensity=0;flash.shadows=LightShadows.None;flash.renderMode=LightRenderMode.ForcePixel;flash.enabled=false;
                var face=new GameObject("Boobees flash panel pulse"){layer=gameObject.layer};face.transform.SetParent(visuals,false);
                face.transform.localPosition=panel+normal*.0015f;
                face.transform.localRotation=Quaternion.LookRotation(normal,Vector3.up);
                Vector2 halfSize=CameraFront?.flashHalfSize ?? new Vector2(ModelSize.x*.0375f,ModelSize.y*.020f);
                float halfWidth=halfSize.x,halfHeight=halfSize.y;
                flashMesh=new Mesh{name="Boobees camera flash face",
                    vertices=new[]{new Vector3(-halfWidth,-halfHeight,0),new Vector3(halfWidth,-halfHeight,0),new Vector3(halfWidth,halfHeight,0),new Vector3(-halfWidth,halfHeight,0)},
                    normals=new[]{Vector3.forward,Vector3.forward,Vector3.forward,Vector3.forward},triangles=new[]{0,1,2,0,2,3}};
                flashMesh.RecalculateBounds();face.AddComponent<MeshFilter>().sharedMesh=flashMesh;
                flashMaterial=new Material(Shader.Find("Standard")){name="Boobees camera flash pulse",color=Color.white};
                flashMaterial.EnableKeyword("_EMISSION");flashMaterial.SetColor("_EmissionColor",Color.white*16);
                flashMaterial.globalIlluminationFlags=MaterialGlobalIlluminationFlags.None;
                flashFace=face.AddComponent<MeshRenderer>();flashFace.sharedMaterial=flashMaterial;
                flashFace.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;flashFace.receiveShadows=false;flashFace.enabled=false;
            }
        }

        internal void ImpactLight()=>ThroneImpact(.35f);
        internal void ImpactMedium()=>ThroneImpact(.65f);
        internal void ImpactHeavy()=>ThroneImpact(1);
        private void ThroneImpact(float strength)
        {
            React(strength);
            ValuableNoise.Report(transform.position, ValuableNoise.ThroneBounceRadius);
        }

        internal void React(float strength)
        { reactionAt=Time.time;reactionStrength=Mathf.Clamp01(strength); }

        private void OnCollisionEnter(Collision collision)
        {
            if(!pillowBody || collision.contactCount==0)return;
            float impact=Mathf.Min(collision.relativeVelocity.magnitude,collision.impulse.magnitude/pillowBody!.mass);
            if(impact>.4f)React(Mathf.Clamp01((impact-.4f)*.45f));
        }

        private void Update()
        {
            double now=Now;
            if(owner.Kind==CoopKind.Box)Event(owner.BoxOpened?owner.BoxOpenedAt:-1000,now);
            if(owner.Kind==CoopKind.Camera)
            {
                Event(owner.PrintedAt,now);
                float age=(float)(now-displayAt);
                float envelope=age>=0 && age<FlashDuration?1-age/FlashDuration:0;
                float intensity=FlashIntensity*envelope;
                if(flash){flash!.intensity=intensity;flash.enabled=intensity>0;}
                if(flashFace){flashFace!.enabled=envelope>0;flashMaterial!.SetColor("_EmissionColor",Color.white*(16*envelope));}
                float motor=age>=0 && age<.95f?Mathf.Sin(age*110)*.0015f*Mathf.Sin(age*Mathf.PI/.95f):0;
                visuals.localPosition=restPosition+Vector3.forward*motor;
            }
            if(owner.Kind==CoopKind.Throne || owner.Kind==CoopKind.Pillow)
            {
                float age=Time.time-reactionAt;
                float deformation=age>=0 && age<.6f?Mathf.Sin(age*28)*Mathf.Exp(-age*8)*reactionStrength:0;
                float squash=(owner.Kind==CoopKind.Throne?.045f:.03f)*deformation;
                visuals.localScale=Vector3.Scale(restScale,new Vector3(1+squash*.5f,1-squash,1+squash*.5f));
                visuals.localPosition=restPosition+Vector3.up*(-ModelSize.y*.5f*squash);
            }
            if(pour)
            {
                float total=0;foreach(BooLiquidVolume cup in owner.Cups)total+=cup.Remaining;
                float loss=Mathf.Max(0,liquidTotal-total);liquidTotal=total;
                bool spilling = now - owner.LastSpillAt < .35;
                if(spilling)spillEnergy+=loss*3.5f;
                spillEnergy*=Mathf.Exp(-Time.deltaTime/.22f);
                pour!.volume=MaxPourVolume*Mathf.Clamp01(spillEnergy/.15f);
                if (pour.volume > .003f)
                {
                    if (!pour.isPlaying) pour.Play();
                    if (spilling)
                        ValuableNoise.ReportPeriodically(pour.transform.position,
                            ValuableNoise.PourRadius(pour.volume / MaxPourVolume), ref nextPourNoiseAt);
                }
                else if(pour.isPlaying)pour.Stop();
            }
        }

        private void Event(double epoch,double now)
        {
            if(epoch<=eventSeen)return;
            eventSeen=epoch;double elapsed=Math.Max(0,now-epoch);
            displayAt=elapsed<.35?now:epoch;
            if(!cue || elapsed>=cue!.clip.length)return;
            cue.Stop();cue.timeSamples=elapsed<.35?0:Mathf.Clamp((int)(elapsed*cue.clip.frequency),0,cue.clip.samples-1);cue.Play();
        }

        private void OnDisable()
        {
            if(cue)cue!.Stop();if(pour)pour!.Stop();if(flash){flash!.enabled=false;flash.intensity=0;}
            if(flashFace)flashFace!.enabled=false;
            spillEnergy=0;
            if(visuals){visuals.localScale=restScale;visuals.localPosition=restPosition;}
        }

        private void OnDestroy()
        {
            if(flashMaterial)Destroy(flashMaterial);
            if(flashMesh)Destroy(flashMesh);
        }
    }
}
