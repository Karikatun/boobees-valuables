using System;
using System.IO;
using System.Text.Json;
using BoobeesValuables;

internal static class CoopRulesTests
{
    private static void Check(bool value, string message) { if (!value) throw new Exception(message); }
    private static void Near(float a, float b, string message) => Check(Math.Abs(a-b) < .0001f, message);
    private static int Main(string[] args)
    {
        var box = new BooBoxGate();
        Check(!box.TryOpen(10000, 10000), "Undamaged box opened");
        Check(!box.TryOpen(6000, 10000), "Exactly 60% opened");
        Check(box.TryOpen(5999, 10000), "Below 60% did not open");
        Check(!box.TryOpen(5000, 10000) && box.Opened, "Box opened twice");
        Check(!box.TryOpen(9000, 10000) && box.Opened, "Repair silently rearmed box");
        Check(!new BooBoxGate().TryOpen(0, 0), "Uninitialized box opened");
        var voice = new DamageVoiceGate();
        Check(!voice.TryPlay(100,100,0,1), "No-loss sound");
        Check(!voice.TryPlay(100,110,0,1), "Value gain sound");
        Check(voice.TryPlay(100,99,0,1), "Damage sound missing");
        Check(!voice.TryPlay(99,98,.2,1), "Damage voice spam");
        Check(voice.TryPlay(98,97,1,1), "Voice failed after cooldown");
        var wallet = new PhotoBudget(); int spawned = 0;
        Check(!wallet.TryPrint(599,0,()=>{spawned++;return true;},out _) && spawned==0,"Insufficient funds created photo");
        Check(!wallet.TryPrint(1200,0,()=>false,out float failed) && failed==1200,"Failed spawn debited camera");
        bool reentered = true;
        Check(wallet.TryPrint(1200,0,()=>{reentered=wallet.TryPrint(1200,0,()=>true,out _);spawned++;return true;},out float paid),"Paid photo failed");
        Near(paid + PhotoBudget.Price,1200,"Photo minted value");
        Check(!reentered && !wallet.TryPrint(paid,.1,()=>true,out _),"Reentry or duplicate print allowed");
        Check(wallet.TryPrint(600,3,()=>true,out float zero) && zero==0,"Exact 600 transfer failed");
        var throwing = new PhotoBudget();
        try { throwing.TryPrint(1000,0,()=>throw new InvalidOperationException(),out _); }
        catch(InvalidOperationException) { }
        Check(throwing.TryPrint(1000,0,()=>true,out float retry) && retry==400,"Failed capture locked camera");
        Check(!new PhotoBudget().TryPrint(float.NaN,0,()=>true,out _),"Invalid value accepted");
        Near(CupMath.MaximumRetained(0,1,0,.18f,.4f),1,"Upright cup leaks");
        Near(CupMath.MaximumRetained(0,-1,0,.18f,.4f),0,"Inverted cup retains liquid");
        Near(CupMath.MaximumRetained(1,0,0,.18f,.4f),0,"Sideways cup retains liquid");
        float previous=1;
        for(int degrees=0;degrees<=180;degrees+=5)
        {
            float angle=degrees*(float)Math.PI/180;
            float safe=CupMath.MaximumRetained((float)Math.Sin(angle),(float)Math.Cos(angle),0,.18f,.4f);
            Check(safe>=0 && safe<=1 && safe<=previous+.0001f,"Capacity not bounded/monotonic");previous=safe;
        }
        float left=1;
        Near(CupMath.Spill(ref left,1,.02f),0,"Upright changed contents");
        for(int i=0;i<1000;i++) { float before=left; CupMath.Spill(ref left,0,.02f); Check(left<=before && left>=0,"Liquid increased or negative"); }
        Near(left,0,"Upside-down cup never emptied");
        Near(CupMath.Spill(ref left,1,.02f),0,"Empty cup refilled");
        for(int degrees=0;degrees<=70;degrees+=10)
        {
            float angle=degrees*(float)Math.PI/180,nx=(float)Math.Sin(angle),ny=(float)Math.Cos(angle);
            float plane=CupMath.SurfacePlane(nx,ny,0,.18f,.4f,.5f);
            Near(CupMath.VolumeBelow(nx,ny,0,plane,.18f,.4f),.5f*CupMath.InitialFill,"Surface plane and volume disagree");
        }
        var result=new {success=true,boxStrictlyBelow60=true,boxOnce=true,damageOnlyVoice=true,photoConserves600=true,failedPhotoNoDebit=true,photoReentryRejected=true,liquidMonotonic=true,liquidUprightStable=true,liquidSurfaceMatchesVolume=true,scope="Executable pure C# rules only; no Unity, game, physics or network execution"};
        string json=JsonSerializer.Serialize(result,new JsonSerializerOptions{WriteIndented=true});
        File.WriteAllText(args[0],json); Console.WriteLine(json); return 0;
    }
}
