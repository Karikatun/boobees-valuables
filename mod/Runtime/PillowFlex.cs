using System.Collections.Generic;
using UnityEngine;

namespace BoobeesValuables
{
    // Local cosmetic beam state plus matching poses for the original compound hulls.
    internal sealed class PillowFlex : MonoBehaviour
    {
        private Rigidbody body=null!;
        private PhysGrabObject grab=null!;
        private Transform visuals=null!,hitboxes=null!;
        private RoomVolumeCheck room=null!;
        private PhysicsMaterial soft=null!;
        private Vector3 visualOrigin,roomSize,roomCenter,lastPosition,lastVelocity;
        private Vector3 bend,velocity;
        private float supportA,supportB;
        private float minGripHeight,maxGripHeight;
        private bool twoSupports,sampled;
        private readonly List<HullPose> hulls=new List<HullPose>();
        internal PillowBendShape Shape { get; private set; }
        internal int Revision { get; private set; }

        private void Awake()
        {
            body=GetComponent<Rigidbody>();grab=GetComponent<PhysGrabObject>();room=GetComponent<RoomVolumeCheck>();
            visuals=transform.Find("Boobees Visuals");hitboxes=transform.Find("Boobees Hitboxes");
            visualOrigin=visuals.localPosition;roomSize=room.currentSize;roomCenter=room.CheckPosition;
            var restBounds=visuals.GetComponentInChildren<MeshFilter>(true).sharedMesh.bounds;
            minGripHeight=restBounds.min.y;maxGripHeight=restBounds.max.y;
            soft=new PhysicsMaterial("Boobees soft pillow")
            {
                bounciness=.18f,dynamicFriction=.65f,staticFriction=.75f,
                bounceCombine=PhysicsMaterialCombine.Maximum,frictionCombine=PhysicsMaterialCombine.Average
            };
            foreach(var collider in hitboxes.GetComponentsInChildren<MeshCollider>(true))
                hulls.Add(new HullPose(collider));
        }

        private void FixedUpdate()
        {
            // Native OverrideTimersTick otherwise restores PhysGrabObject's material after spawn.
            if(grab.colliders.Count>0)grab.OverrideMaterial(soft,.25f);
            float low=float.PositiveInfinity,high=float.NegativeInfinity;int holders=0;
            foreach(var holder in grab.playerGrabbing)
            {
                if(!holder)continue;
                // RayCheck's physGrabPointPosition is a cached ray hit, not the moving grip.
                Transform gripFrame=holder.grabbedObjectTransform;
                Vector3 worldPoint;
                if(gripFrame)worldPoint=gripFrame.TransformPoint(holder.localGrabPosition);
                else if(holder.physGrabPoint)worldPoint=holder.physGrabPoint.position;
                else continue;
                Vector3 point=transform.InverseTransformPoint(worldPoint)-visualOrigin;
                low=Mathf.Min(low,point.y);high=Mathf.Max(high,point.y);holders++;
            }
            float dt=Time.fixedDeltaTime;
            Vector3 speed=body.isKinematic?(body.position-lastPosition)/dt:body.linearVelocity;
            Vector3 acceleration=sampled?(speed-lastVelocity)/dt:Vector3.zero;
            sampled=true;lastPosition=body.position;lastVelocity=speed;
            Vector3 target=Vector3.zero;
            if(holders>0)
            {
                supportA=Mathf.Clamp(low,minGripHeight,maxGripHeight);supportB=Mathf.Clamp(high,minGripHeight,maxGripHeight);
                twoSupports=supportB-supportA>.12f;
                Vector3 load=Quaternion.Inverse(body.rotation)*(Physics.gravity-Vector3.ClampMagnitude(acceleration,15)*.35f)/9.81f;
                float massScale=Mathf.Clamp(Mathf.Sqrt(body.mass/2f),.8f,1.3f);
                // Retain gravity's full direction: a front-side grip must not force a rear curl.
                target=load*(.30f*massScale);
                if(twoSupports)target*=.7f;
            }
            Vector3 before=bend;PillowBendShape.Advance(ref bend,ref velocity,target,dt);
            // Grip changes also change the beam field while its amplitude stays steady.
            if(bend==Vector3.zero && before==Vector3.zero && holders==0)return;
            Shape=new PillowBendShape(bend,supportA,supportB,twoSupports);Revision++;
            ApplyHulls();
        }

        private void ApplyHulls()
        {
            if(Shape.Flat)
            {
                foreach(var hull in hulls)hull.Restore();room.currentSize=roomSize;room.CheckPosition=roomCenter;return;
            }
            Bounds? total=null;
            foreach(var hull in hulls)
            {
                Quaternion rotation=Shape.RotationAt(hull.Center.y)*hull.Rotation;
                hull.Transform.localRotation=rotation;
                hull.Transform.localPosition=Shape.MapPoint(hull.Center)-rotation*hull.MeshBounds.center;
                for(int i=0;i<8;i++)
                {
                    Vector3 c=hull.MeshBounds.center+Vector3.Scale(hull.MeshBounds.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1));
                    Vector3 p=hitboxes.localPosition+hull.Transform.localPosition+rotation*c;
                    if(total.HasValue){var b=total.Value;b.Encapsulate(p);total=b;}else total=new Bounds(p,Vector3.zero);
                }
            }
            if(total.HasValue){room.CheckPosition=total.Value.center;room.currentSize=total.Value.size+new Vector3(.02f,.02f,.02f);}
        }

        private void OnCollisionEnter(Collision collision)
        {
            if(!body || collision.contactCount==0)return;
            Vector3 local=Quaternion.Inverse(body.rotation)*collision.relativeVelocity;
            velocity+=Vector3.ClampMagnitude(local*.08f,.5f);
        }

        private void OnDisable()
        {
            bend=velocity=Vector3.zero;Shape=default;Revision++;sampled=false;
            foreach(var hull in hulls)hull.Restore();
            if(room){room.currentSize=roomSize;room.CheckPosition=roomCenter;}
        }
        private void OnDestroy(){if(soft)Destroy(soft);}

        private readonly struct HullPose
        {
            internal readonly Transform Transform;
            internal readonly Vector3 Position,Center;
            internal readonly Quaternion Rotation;
            internal readonly Bounds MeshBounds;
            internal HullPose(MeshCollider collider)
            {
                Transform=collider.transform;Position=Transform.localPosition;Rotation=Transform.localRotation;
                MeshBounds=collider.sharedMesh.bounds;Center=Position+Rotation*MeshBounds.center;
            }
            internal void Restore(){if(Transform){Transform.localPosition=Position;Transform.localRotation=Rotation;}}
        }
    }
}
