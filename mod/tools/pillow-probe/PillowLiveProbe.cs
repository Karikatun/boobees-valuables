using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using HarmonyLib;
using Newtonsoft.Json;
using REPOLib.Modules;
using UnityEngine;

[BepInPlugin("bzone.boobees.pillowliveprobe","Private native pickup trace","1.0.0")]
[BepInDependency("bzone.boobeesvaluables")]
public sealed class PillowLiveProbe:BaseUnityPlugin
{
    private const BindingFlags Flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    private string output="";
    private readonly Dictionary<string,object?> report=new Dictionary<string,object?>();
    private readonly List<object> samples=new List<object>();
    private static PlayerLocalCamera? targetCamera;
    private static Transform? drivenCamera;
    private static object? F(object o,string n)=>o.GetType().GetField(n,Flags)?.GetValue(o);
    private static float[] V(Vector3 p)=>new[]{p.x,p.y,p.z};
    private static float[] V(Vector2 p)=>new[]{p.x,p.y};
    private static void CameraResult(PlayerLocalCamera __instance,ref Transform __result)
    {if(__instance==targetCamera&&drivenCamera)__result=drivenCamera!;}
    private void Awake()
    {
        string[] args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,"-boobees-live-probe");
        if(i<0||i+1>=args.Length)throw new Exception("Private live probe flag missing");output=Path.GetFullPath(args[i+1]);Directory.CreateDirectory(output);
        if(!Application.persistentDataPath.EndsWith("playtest-v1/game/userdata".Replace('/',Path.DirectorySeparatorChar)))throw new Exception("Not the private game");
        Application.runInBackground=true;AudioListener.volume=0;
        new Harmony("bzone.boobees.native-camera-trace").Patch(AccessTools.Method(typeof(PlayerLocalCamera),"GetOverrideTransform"),postfix:new HarmonyMethod(typeof(PillowLiveProbe),nameof(CameraResult)));
        StartCoroutine(Guard(Run()));
    }
    private void Save()=>File.WriteAllText(Path.Combine(output,"live-probe.json"),JsonConvert.SerializeObject(report,Formatting.Indented));
    private IEnumerator Guard(IEnumerator run)
    {
        while(true)
        {
            object? step;
            try{if(!run.MoveNext())break;step=run.Current;}
            catch(Exception e){report["error"]=e.ToString();report["samples"]=samples;Save();Logger.LogError(e);Application.Quit(1);yield break;}
            yield return step;
        }
        report["success"]=true;report["samples"]=samples;Save();Application.Quit(0);
    }
    private IEnumerator Run()
    {
        float deadline=Time.realtimeSinceStartup+90;
        while(!RunManager.instance||!GameManager.instance||!StatsManager.instance||!DataDirector.instance||!SemiFunc.MenuLevel()||Valuables.RegisteredValuables.Count(r=>r.PrefabName.StartsWith("Boobees "))!=10)
        {if(Time.realtimeSinceStartup>deadline)throw new Exception("Menu timeout");yield return null;}
        yield return new WaitForSecondsRealtime(1);GameManager.instance.SetGameMode(0);if(MenuManager.instance)MenuManager.instance.PageCloseAll();SemiFunc.MenuActionSingleplayerGame(null,null);
        deadline=Time.realtimeSinceStartup+90;
        while(!LevelGenerator.Instance||!LevelGenerator.Instance.Generated||!GameDirector.instance||SemiFunc.MenuLevel()||!PlayerAvatar.instance||!PlayerAvatar.instance.physGrabber)
        {if(Time.realtimeSinceStartup>deadline)throw new Exception("Level timeout");yield return null;}
        yield return new WaitForSecondsRealtime(8);
        var avatar=PlayerAvatar.instance;var grabber=avatar.physGrabber;
        report["localAvatar"]=F(avatar,"isLocal");targetCamera=avatar.localCamera;
        var original=targetCamera.GetOverrideTransform();var initialCamera=original.position;var initialRotation=original.rotation;
        drivenCamera=new GameObject("Private camera movement driver").transform;drivenCamera.position=initialCamera;drivenCamera.rotation=initialRotation;
        var entry=Valuables.RegisteredValuables.Single(r=>r.PrefabName=="Boobees Boo Hug Pillow");
        Vector3 forward=Vector3.ProjectOnPlane(drivenCamera.forward,Vector3.up).normalized;
        float spawnDistance=Mathf.Clamp((F(grabber,"grabRange") is float range?range:2.5f)*.5f,.8f,1.5f);
        var item=Valuables.SpawnValuable(entry,initialCamera+forward*spawnDistance-Vector3.up*1.35f,Quaternion.LookRotation(forward))??throw new Exception("Spawn failed");
        var physical=item.GetComponent<PhysGrabObject>();var body=item.GetComponent<Rigidbody>();
        physical.OverrideIndestructible(20);yield return new WaitForSecondsRealtime(.7f);
        var visual=item.transform.Find("Boobees Visuals");var filter=visual.GetComponentsInChildren<MeshFilter>().Single();
        var sway=item.GetComponents<MonoBehaviour>().Single(c=>c.GetType().Name=="BooBeeSway");
        var flex=item.GetComponents<MonoBehaviour>().Single(c=>c.GetType().Name=="PillowFlex");
        var bounds=filter.GetComponent<Renderer>().bounds;
        Vector3 direction=(bounds.center-initialCamera).normalized;
        var hits=Physics.RaycastAll(initialCamera,direction,6,~0,QueryTriggerInteraction.Ignore).Where(h=>h.collider.attachedRigidbody==body).OrderBy(h=>h.distance).ToArray();
        if(hits.Length==0)throw new Exception("No actual pillow collider hit from local camera");
        initialRotation=Quaternion.LookRotation(direction,Vector3.up);drivenCamera.rotation=initialRotation;
        int nativeMask=(int)(LayerMask)F(grabber,"mask")!;
        report["beforePickup"]=new
        {
            avatarDisabled=F(avatar,"isDisabled"),avatarDead=F(avatar,"deadSet"),inputDisable=F(PlayerController.instance,"InputDisableTimer"),
            objectGrabDisable=F(physical,"grabDisableTimer"),grabRange=F(grabber,"grabRange"),
            nativeHits=Physics.RaycastAll(drivenCamera.position,drivenCamera.forward,10,nativeMask,QueryTriggerInteraction.Ignore).OrderBy(h=>h.distance).Take(4).Select(h=>new{h.collider.name,tag=h.collider.tag,layer=h.collider.gameObject.layer,h.distance,body=h.collider.attachedRigidbody?.name}).ToArray()
        };
        typeof(PhysGrabber).GetField("debugStickyGrabber",Flags)!.SetValue(grabber,true);
        for(int attempt=0;attempt<30;attempt++)
        {
            typeof(PhysGrabber).GetMethod("RayCheck",Flags)!.Invoke(grabber,new object[]{false});
            typeof(PhysGrabber).GetMethod("RayCheck",Flags)!.Invoke(grabber,new object[]{true});
            yield return new WaitForSecondsRealtime(.1f);
            if(grabber.grabbed)break;
        }
        if(!grabber.grabbed||!ReferenceEquals(F(grabber,"grabbedPhysGrabObject"),physical))throw new Exception("Full native RayCheck did not pick up the pillow");
        report["grabbedUsingRealRaycast"]=true;report["completeNativeRayCheck"]=true;report["hitCollider"]=hits[0].collider.name;report["grabTransformIsRoot"]=grabber.grabbedObjectTransform==item.transform;
        report["initialCachedRayGrip"]=V(grabber.physGrabPointPosition);
        report["method"]="Complete native RayCheck(true) pickup and native debug sticky input; only the camera transform is driven. No supporter-list, grip-field, body pose or kinematic overrides.";
        int heldFrames=0;float maxSway=0,maxAnchorError=0;var start=Time.time;
        Vector3[]? rest=null;int[]? leftMarkers=null,rightMarkers=null;
        var markerPeaks=new Dictionary<string,float>();
        var captures=new List<object>();float nextCapture=1;
        for(int frame=0;frame<500;frame++)
        {
            float t=Time.time-start;if(t>7)break;
            string phase=t<1?"still":t<3?"mild":t<5.5f?"strong":"settle";
            float moving=phase=="mild"?Mathf.Sin((t-1)*Mathf.PI/2):phase=="strong"?Mathf.Sin((t-3)*Mathf.PI/2.5f):0;
            float position=phase=="mild"?.08f:.28f,angle=phase=="mild"?5:16;
            drivenCamera.position=initialCamera+initialRotation*new Vector3(position*Mathf.Sin(t*9)*moving,position*.4f*Mathf.Sin(t*7)*moving,0);
            drivenCamera.rotation=initialRotation*Quaternion.Euler(angle*.6f*Mathf.Sin(t*9)*moving,angle*Mathf.Sin(t*7)*moving,0);
            physical.OverrideIndestructible(.5f);
            yield return new WaitForFixedUpdate();
            yield return new WaitForEndOfFrame();
            bool held=grabber.grabbed&&ReferenceEquals(F(grabber,"grabbedPhysGrabObject"),physical)&&physical.playerGrabbing.Contains(grabber);if(held)heldFrames++;
            Vector3 actual=grabber.grabbedObjectTransform?grabber.grabbedObjectTransform.TransformPoint(grabber.localGrabPosition):Vector3.zero;
            Vector3 live=grabber.physGrabPoint?grabber.physGrabPoint.position:Vector3.zero;
            maxAnchorError=Mathf.Max(maxAnchorError,(actual-grabber.physGrabPointPosition).magnitude);
            var offset=F(sway,"offset") is Vector2 a?a:Vector2.zero;maxSway=Mathf.Max(maxSway,Mathf.Max(Mathf.Abs(offset.x),Mathf.Abs(offset.y)));
            if(F(sway,"pillowLeft") is Vector3 pl)maxSway=Mathf.Max(maxSway,pl.magnitude);
            if(F(sway,"pillowRight") is Vector3 pr)maxSway=Mathf.Max(maxSway,pr.magnitude);
            object? sheet=F(sway,"sheet");
            if(rest==null&&sheet!=null)
            {
                rest=(Vector3[])F(sheet,"restPoints")!;
                float Distance(Vector3 p,float x){p-=new Vector3(x,.355f,-.195f);return p.x*p.x/(.205f*.205f)+p.y*p.y/(.235f*.235f)+p.z*p.z/(.18f*.18f);}
                leftMarkers=Enumerable.Range(0,rest.Length).OrderBy(i=>Distance(rest[i],-.145f)).Take(20).ToArray();
                rightMarkers=Enumerable.Range(0,rest.Length).OrderBy(i=>Distance(rest[i],.145f)).Take(20).ToArray();
            }
            float leftResidual=0,rightResidual=0;
            float? downAlignment=null,supportError=null;
            if(rest!=null)
            {
                var shape=flex.GetType().GetProperty("Shape",Flags)!.GetValue(flex)!;var map=shape.GetType().GetMethod("MapPoint",Flags)!;
                if(held)
                {
                    Vector3 origin=F(flex,"visualOrigin") is Vector3 o?o:visual.localPosition;
                    var localActual=item.transform.InverseTransformPoint(actual)-origin;
                    if(F(flex,"supportA") is float support)supportError=Mathf.Abs(support-localActual.y);
                    var axis=new Vector3(0,localActual.y>0?-.95f:.95f,0);
                    var delta=(Vector3)map.Invoke(shape,new object[]{axis})!-axis;
                    if(delta.sqrMagnitude>.00001f)downAlignment=Vector3.Dot(item.transform.TransformDirection(delta.normalized),Physics.gravity.normalized);
                }
                var points=filter.sharedMesh.vertices;
                foreach(int i in leftMarkers!)leftResidual+=(points[i]-(Vector3)map.Invoke(shape,new object[]{rest[i]})!).magnitude/leftMarkers!.Length;
                foreach(int i in rightMarkers!)rightResidual+=(points[i]-(Vector3)map.Invoke(shape,new object[]{rest[i]})!).magnitude/rightMarkers!.Length;
                float peak=Mathf.Max(leftResidual,rightResidual);
                if(!markerPeaks.TryGetValue(phase,out float previous)||peak>previous+.002f)
                {
                    markerPeaks[phase]=peak;
                    File.WriteAllText(Path.Combine(output,"mesh-"+phase+".json"),JsonConvert.SerializeObject(new{positions=points.Select(V).ToArray(),normals=filter.sharedMesh.normals.Select(V).ToArray(),leftResidual,rightResidual}));
                }
                if(phase=="mild"&&t>=nextCapture)
                {
                    nextCapture=t+.095f;string filename="native-frame-"+captures.Count.ToString("D3")+".bpf";
                    var normals=filter.sharedMesh.normals;
                    using(var writer=new BinaryWriter(File.Create(Path.Combine(output,filename))))
                    {
                        writer.Write(new byte[]{66,80,70,49});writer.Write(points.Length);
                        for(int i=0;i<points.Length;i++){writer.Write(points[i].x);writer.Write(points[i].y);writer.Write(points[i].z);writer.Write(normals[i].x);writer.Write(normals[i].y);writer.Write(normals[i].z);}
                    }
                    captures.Add(new{filename,time=Time.time-start,leftResidual,rightResidual});
                }
            }
            object? bendValue=F(flex,"bend");
            samples.Add(new {time=Time.time-start,phase,held,leftResidual,rightResidual,downAlignment,supportError,bodyPosition=V(body.position),bodyRotation=V(body.rotation.eulerAngles),velocity=V(body.linearVelocity),actualGrip=V(actual),liveGrip=V(live),rayFieldGrip=V(grabber.physGrabPointPosition),puller=V(grabber.physGrabPointPullerPosition),nativeLocalGrip=V(grabber.localGrabPosition),supportA=F(flex,"supportA"),supportB=F(flex,"supportB"),bend=bendValue is Vector2 b?V(b):bendValue is Vector3 b3?V(b3):null,swayOffset=V(offset),drawnOffset=F(sway,"drawnOffset") is Vector2 d?V(d):null});
        }
        report["heldFrames"]=heldFrames;report["totalFrames"]=samples.Count;report["maximumChestSpringOffset"]=maxSway;report["maximumStaleRayGripError"]=maxAnchorError;report["independentChestMarkerPeaks"]=markerPeaks;report["nativeMeshFrames"]=captures;
        typeof(PhysGrabber).GetField("debugStickyGrabber",Flags)!.SetValue(grabber,false);grabber.ReleaseObject(-1,.1f);
        targetCamera=null;drivenCamera=null;
    }
}
