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

[BepInPlugin("bzone.boobees.pillowprobe","Private pillow integration probe","1.0.0")]
[BepInDependency("bzone.boobeesvaluables")]
public sealed class PillowProbe : BaseUnityPlugin
{
    private string output="";
    private readonly Dictionary<string,object?> report=new Dictionary<string,object?>();
    private const BindingFlags Flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    private static bool controlledHold;
    private static GameObject? heldItem;
    private static PhysGrabber? heldGrabber;
    private static Transform? heldPoint;
    private static Vector3 heldPosition;
    private static readonly List<object> supportSamples=new List<object>();
    private static object? Field(object target,string name)=>target.GetType().GetField(name,Flags)?.GetValue(target);
    private void Awake()
    {
        var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,"-boobees-pillow-probe");
        if(i<0||i+1>=args.Length)throw new InvalidOperationException("Private probe flag required");
        output=Path.GetFullPath(args[i+1]);Directory.CreateDirectory(output);
        if(!Application.persistentDataPath.EndsWith("playtest-v1/game/userdata".Replace('/',Path.DirectorySeparatorChar)))
            throw new InvalidOperationException("Not the owned private game");
        Application.runInBackground=true;AudioListener.volume=0;StartCoroutine(Guard(Run()));
        var mod=AppDomain.CurrentDomain.GetAssemblies().Single(a=>a.GetName().Name=="BoobeesValuables");
        var harmony=new Harmony("bzone.boobees.private-support-driver");
        foreach(string name in new[]{"BooBeeSway","PillowFlex"})
        {
            var type=mod.GetType("BoobeesValuables."+name);
            if(type!=null)harmony.Patch(AccessTools.Method(type,"FixedUpdate"),prefix:new HarmonyMethod(typeof(PillowProbe),nameof(SupplySupport)),postfix:new HarmonyMethod(typeof(PillowProbe),nameof(SampleSupport)));
        }
    }
    private static void SampleSupport(MonoBehaviour __instance)
    {
        if(!controlledHold||!heldItem||__instance.gameObject!=heldItem||__instance.GetType().Name!="PillowFlex")return;
        if(supportSamples.Count>=8)return;
        var physical=heldItem.GetComponent<PhysGrabObject>();var body=heldItem.GetComponent<Rigidbody>();
        supportSamples.Add(new {gravity=Physics.gravity.ToString(),localGravity=(Quaternion.Inverse(body.rotation)*Physics.gravity).ToString(),mass=body.mass,
            holders=physical.playerGrabbing.Count,grip=heldGrabber!.physGrabPointPosition.ToString(),origin=heldItem.transform.position.ToString(),rotation=body.rotation.eulerAngles.ToString(),
            bend=Field(__instance,"bend")?.ToString(),speed=Field(__instance,"velocity")?.ToString(),support=Field(__instance,"supportA"),sampled=Field(__instance,"sampled")});
    }
    private static void SupplySupport(MonoBehaviour __instance)
    {
        if(!controlledHold||!heldItem||!heldGrabber||!heldPoint||__instance.gameObject!=heldItem)return;
        var physical=heldItem!.GetComponent<PhysGrabObject>();var body=heldItem.GetComponent<Rigidbody>();
        body.isKinematic=true;body.position=heldPosition;body.rotation=Quaternion.Euler(0,0,65);
        // The unattended player's input loop prunes simulated events. Supply the controller's
        // supporter-list input directly, just as an integration fixture supplies an input port.
        if(!physical.playerGrabbing.Contains(heldGrabber!))physical.playerGrabbing.Add(heldGrabber!);
        heldGrabber!.physGrabPointPosition=heldPoint!.position;heldGrabber.physGrabPointPullerPosition=heldPoint.position;
    }
    private IEnumerator Guard(IEnumerator test)
    {
        while(true)
        {
            object? next;
            try{if(!test.MoveNext())break;next=test.Current;}
            catch(Exception e){report["error"]=e.ToString();Save();Logger.LogError(e);Application.Quit(1);yield break;}
            yield return next;
        }
        report["success"]=true;Save();Application.Quit(0);
    }
    private void Save()=>File.WriteAllText(Path.Combine(output,"probe.json"),JsonConvert.SerializeObject(report,Formatting.Indented));
    private IEnumerator Run()
    {
        float deadline=Time.realtimeSinceStartup+90;
        while(!RunManager.instance||!GameManager.instance||!StatsManager.instance||!DataDirector.instance||!SemiFunc.MenuLevel()||Valuables.RegisteredValuables.Count(r=>r.PrefabName.StartsWith("Boobees "))!=10)
        {if(Time.realtimeSinceStartup>deadline)throw new Exception("Menu/registrations not ready");yield return null;}
        yield return new WaitForSecondsRealtime(1);
        GameManager.instance.SetGameMode(0);if(MenuManager.instance)MenuManager.instance.PageCloseAll();
        SemiFunc.MenuActionSingleplayerGame(null,null);deadline=Time.realtimeSinceStartup+90;
        while(!LevelGenerator.Instance||!LevelGenerator.Instance.Generated||!GameDirector.instance||SemiFunc.MenuLevel()||!UnityEngine.Object.FindFirstObjectByType<PhysGrabber>())
        {if(Time.realtimeSinceStartup>deadline)throw new Exception("Level not ready");yield return null;}
        // The generated flag can precede the final native scene unload; wait for that transition.
        yield return new WaitForSecondsRealtime(8);
        var grabber=UnityEngine.Object.FindFirstObjectByType<PhysGrabber>();
        var entry=Valuables.RegisteredValuables.Single(r=>r.PrefabName=="Boobees Boo Hug Pillow");
        GameObject item=Valuables.SpawnValuable(entry,grabber.transform.position+grabber.transform.forward*2.5f+Vector3.up*.75f,Quaternion.identity)
            ??throw new Exception("Pillow spawn failed");
        Rigidbody body=item.GetComponent<Rigidbody>();body.isKinematic=true;
        yield return new WaitForSeconds(.25f);
        var sway=item.GetComponents<MonoBehaviour>().Single(c=>c.GetType().Name=="BooBeeSway");
        var feedback=item.GetComponents<MonoBehaviour>().Single(c=>c.GetType().Name=="CoopFeedback");
        var coop=item.GetComponents<MonoBehaviour>().Single(c=>c.GetType().Name=="CoopValuable");
        var visual=item.transform.Find("Boobees Visuals");var filter=visual.GetComponentsInChildren<MeshFilter>().Single();
        var colliders=item.transform.Find("Boobees Hitboxes").GetComponentsInChildren<Collider>();
        var initial=filter.sharedMesh.vertices;
        var initialHullPositions=colliders.Select(c=>c.transform.localPosition).ToArray();
        var initialHullRotations=colliders.Select(c=>c.transform.localRotation).ToArray();
        var hullMeshes=colliders.OfType<MeshCollider>().Select(c=>c.sharedMesh.GetInstanceID()).ToArray();
        report["spawned"]=item.name;report["kind"]=Field(coop,"Kind")?.ToString();
        report["swayEnabled"]=sway.enabled;report["swayProfilePillow"]=Field(sway,"pillow");
        report["swayShapeLeft"]=Field(Field(sway,"shape")!,"LeftCenter")?.ToString();
        report["feedbackModelSize"]=Field(feedback,"ModelSize")?.ToString();
        report["feedbackHasPillowBody"]=Field(feedback,"pillowBody")!=null;
        report["materialsAtSpawn"]=colliders.Select(c=>new {name=c.name,material=c.sharedMaterial?.name,bounce=c.sharedMaterial?.bounciness}).ToArray();
        report["renderers"]=visual.GetComponentsInChildren<Renderer>().Select(r=>new {r.name,r.enabled,active=r.gameObject.activeInHierarchy}).ToArray();
        Save();
        float maxChange=0,maxSquash=0;var scale=visual.localScale;
        sway.GetType().GetMethod("OnDurabilityLost",Flags)!.Invoke(sway,new object[]{body.position,.1f});
        feedback.GetType().GetMethod("React",Flags)!.Invoke(feedback,new object[]{1f});
        for(int frame=0;frame<60;frame++)
        {
            yield return new WaitForFixedUpdate();
            var points=filter.sharedMesh.vertices;
            for(int n=0;n<points.Length;n++)maxChange=Mathf.Max(maxChange,(points[n]-initial[n]).magnitude);
            maxSquash=Mathf.Max(maxSquash,Mathf.Abs(visual.localScale.y-scale.y));
        }
        report["forcedDamageMaxMeshChangeMetres"]=maxChange;report["forcedImpactMaxScaleChange"]=maxSquash;
        report["materialsAfterOneSecond"]=colliders.Select(c=>new {material=c.sharedMaterial?.name,bounce=c.sharedMaterial?.bounciness}).ToArray();
        report["swayOffset"]=Field(sway,"offset")?.ToString();
        if(Field(sway,"sheet") is object sheet && Field(sheet,"restPoints") is Vector3[] rest)initial=rest;
        var support=new GameObject("Private pillow support");support.transform.SetParent(visual,false);
        support.transform.localPosition=new Vector3(0,.55f,-.18f);
        body.rotation=Quaternion.Euler(0,0,65);
        var physical=item.GetComponent<PhysGrabObject>();
        heldItem=item;heldGrabber=grabber;heldPoint=support.transform;heldPosition=body.position;controlledHold=true;
        float heldChange=0;bool nativeHeld=false;
        for(int frame=0;frame<120;frame++)
        {
            // Controlled native support event: no keyboard/beam targeting is emulated here.
            if(!physical.playerGrabbing.Contains(grabber))physical.GrabStarted(grabber);
            grabber.physGrabPointPosition=support.transform.position;
            grabber.physGrabPointPullerPosition=support.transform.position;
            body.isKinematic=true;
            yield return new WaitForFixedUpdate();
            nativeHeld|=physical.playerGrabbing.Count>0;
            if(frame<80)continue;
            var points=filter.sharedMesh.vertices;
            for(int n=0;n<points.Length;n++)heldChange=Mathf.Max(heldChange,(points[n]-initial[n]).magnitude);
        }
        report["nativeGrabEventObserved"]=nativeHeld;
        report["supportInputScope"]="Controlled supporter-list and grip inputs supplied at component FixedUpdate boundary; fixed body pose; not a native beam targeting or human mouse test";
        report["steadyHeldMeshChangeMetres"]=heldChange;
        report["gravityBendExpectationPassed"]=nativeHeld&&heldChange>.08f;
        report["supportSamples"]=supportSamples;
        var heldPoints=filter.sharedMesh.vertices;var heldNormals=filter.sharedMesh.normals;
        File.WriteAllText(Path.Combine(output,"held-mesh.json"),JsonConvert.SerializeObject(new
        {
            positions=heldPoints.Select(p=>new[]{p.x,p.y,p.z}).ToArray(),
            normals=heldNormals.Select(p=>new[]{p.x,p.y,p.z}).ToArray(),
            scope="Actual spawned runtime mesh after stationary controlled native support event"
        }));
        report["heldMaterials"]=colliders.Select(c=>new{material=c.sharedMaterial?.name,bounce=c.sharedMaterial?.bounciness}).ToArray();
        report["hullGeometryUnchanged"]=hullMeshes.SequenceEqual(colliders.OfType<MeshCollider>().Select(c=>c.sharedMesh.GetInstanceID()));
        report["movedHullCount"]=colliders.Where((c,i)=>(c.transform.localPosition-initialHullPositions[i]).sqrMagnitude>.000001f||Quaternion.Angle(c.transform.localRotation,initialHullRotations[i])>.1f).Count();
        report["renderFlexReferencePresent"]=Field(sway,"flex")!=null;
        var flex=item.GetComponents<MonoBehaviour>().FirstOrDefault(c=>c.GetType().Name=="PillowFlex");
        if(flex)
        {
            report["heldFlexBend"]=Field(flex!,"bend")?.ToString();
            report["heldSupportA"]=Field(flex!,"supportA");report["heldSupportB"]=Field(flex!,"supportB");
            report["flexRevision"]=flex!.GetType().GetProperty("Revision",Flags)?.GetValue(flex);
            report["drawnFlexRevision"]=Field(sway,"drawnFlexRevision");
        }
        controlledHold=false;
        physical.GrabEnded(grabber);
        for(int i=0;i<200;i++){body.isKinematic=true;yield return new WaitForFixedUpdate();}
        float releasedChange=0;var settled=filter.sharedMesh.vertices;
        for(int i=0;i<settled.Length;i++)releasedChange=Mathf.Max(releasedChange,(settled[i]-initial[i]).magnitude);
        report["releasedSettledMeshChangeMetres"]=releasedChange;
        report["actualUnityExecution"]=true;Save();
    }
}
