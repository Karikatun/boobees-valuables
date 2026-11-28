using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace BoobeesValuables
{
    // Drive the sheet from world motion. The game's rigidbody and collider meshes are read-only here.
    internal sealed class BooBeeSway : MonoBehaviour
    {
        [SerializeField] private bool pillow;
        private SheetSwayShape shape;
        private Vector3 restVisualOrigin;
        private PillowFlex? flex;
        private int drawnFlexRevision=-1;

        private Rigidbody body = null!;
        private PhysGrabObject grab = null!;
        private Transform visuals = null!;
        private SheetMesh? sheet;
        private Vector3 lastLeftPoint, lastRightPoint, lastLeftVelocity, lastRightVelocity;
        private Vector3 lastPullPoint, lastPullVelocity;
        private PhysGrabber? lastHolder;
        private bool hasSample, wasKinematic;
        private Vector2 impactKick;
        private Vector2 offset, previousOffset, speed, drawnOffset;
        private Vector3 pillowLeft,pillowRight,pillowLeftSpeed,pillowRightSpeed,previousPillowLeft,previousPillowRight;
        private Vector3 drawnPillowLeft,drawnPillowRight;
        private Quaternion pillowRotation;
        private bool pillowRotationSampled;

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            grab = GetComponent<PhysGrabObject>();
            visuals = transform.Find("Boobees Visuals");
            shape = pillow ? SheetSwayShape.Pillow : SheetSwayShape.Statue;
            restVisualOrigin = visuals.localPosition;
            if(pillow)flex=GetComponent<PillowFlex>();
        }

        internal void UsePillowProfile() => pillow = true;

        private void OnDisable()
        {
            hasSample = wasKinematic = false;
            lastHolder = null;
            impactKick = offset = previousOffset = speed = drawnOffset = Vector2.zero;
            pillowLeft=pillowRight=pillowLeftSpeed=pillowRightSpeed=previousPillowLeft=previousPillowRight=drawnPillowLeft=drawnPillowRight=Vector3.zero;
            pillowRotationSampled=false;
            sheet?.Draw(Vector2.zero);
        }

        private void OnDestroy() => sheet?.Release();

        private void FixedUpdate()
        {
            float step = Time.fixedDeltaTime;
            Quaternion rotation = body.rotation;
            Quaternion local = Quaternion.Inverse(rotation);
            // Whole-pillow squash is cosmetic; it must not feed back as rigidbody acceleration.
            Vector3 origin = pillow ? restVisualOrigin : visuals.localPosition;
            Vector3 left = body.position + rotation * (origin + shape.LeftCenter);
            Vector3 right = body.position + rotation * (origin + shape.RightCenter);
            bool kinematic = body.isKinematic;
            Vector3 leftVelocity = kinematic ? (left - lastLeftPoint) / step : body.GetPointVelocity(left);
            Vector3 rightVelocity = kinematic ? (right - lastRightPoint) / step : body.GetPointVelocity(right);
            if(pillow)AdvancePillow(local,rotation,leftVelocity,rightVelocity,kinematic,step);
            else
            {
                Vector2 kick = GrabKick(local, step);
                if (impactKick != Vector2.zero)
                {
                    speed = Vector2.Min(speed, -impactKick);
                    impactKick = Vector2.zero;
                }
                else
                {
                    if (hasSample && wasKinematic == kinematic)
                    {
                        Vector2 motion = new Vector2(
                            MotionKick(local * (leftVelocity - lastLeftVelocity), -.6f, step),
                            MotionKick(local * (rightVelocity - lastRightVelocity), .6f, step));
                        if (motion.sqrMagnitude > kick.sqrMagnitude) kick = motion;
                    }
                    speed += kick;
                }
                previousOffset = offset;
                SheetSwayShape.Advance(ref offset.x, ref speed.x, step);
                SheetSwayShape.Advance(ref offset.y, ref speed.y, step);
            }
            // Seed kinematic velocity only after there are two consecutive poses to sample.
            hasSample = !kinematic || wasKinematic;
            wasKinematic = kinematic;
            lastLeftPoint = left;
            lastRightPoint = right;
            lastLeftVelocity = leftVelocity;
            lastRightVelocity = rightVelocity;

        }

        private void AdvancePillow(Quaternion local,Quaternion rotation,Vector3 leftVelocity,Vector3 rightVelocity,bool kinematic,float step)
        {
            if(pillowRotationSampled)
            {
                Quaternion frame=local*pillowRotation;
                pillowLeft=frame*pillowLeft;pillowRight=frame*pillowRight;
                pillowLeftSpeed=frame*pillowLeftSpeed;pillowRightSpeed=frame*pillowRightSpeed;
            }
            pillowRotation=rotation;pillowRotationSampled=true;
            pillowLeft=PillowBreastMotion.Limit(pillowLeft,false);pillowRight=PillowBreastMotion.Limit(pillowRight,true);
            previousPillowLeft=pillowLeft;previousPillowRight=pillowRight;
            Vector3 leftChange=hasSample&&wasKinematic==kinematic?local*(leftVelocity-lastLeftVelocity):Vector3.zero;
            Vector3 rightChange=hasSample&&wasKinematic==kinematic?local*(rightVelocity-lastRightVelocity):Vector3.zero;
            if(leftChange.magnitude>18)leftChange=Vector3.zero;if(rightChange.magnitude>18)rightChange=Vector3.zero;
            Vector3 handChange=PillowHandChange(local,step);
            if(handChange.sqrMagnitude>leftChange.sqrMagnitude)leftChange=handChange;
            if(handChange.sqrMagnitude>rightChange.sqrMagnitude)rightChange=handChange;
            if(impactKick!=Vector2.zero)
            {
                Vector3 down=local*Physics.gravity.normalized;
                pillowLeftSpeed+=down*Mathf.Min(1.3f,impactKick.x*.7f);
                pillowRightSpeed+=down*Mathf.Min(1.3f,impactKick.y*.7f);
                impactKick=Vector2.zero;leftChange=rightChange=Vector3.zero;
            }
            Vector3 gravity=local*Physics.gravity;bool held=lastHolder;
            PillowBreastMotion.Advance(ref pillowLeft,ref pillowLeftSpeed,leftChange,gravity,held,false,step);
            PillowBreastMotion.Advance(ref pillowRight,ref pillowRightSpeed,rightChange,gravity,held,true,step);
        }

        private Vector3 PillowHandChange(Quaternion local,float step)
        {
            PhysGrabber? holder=null;
            foreach(var candidate in grab.playerGrabbing)if(candidate){holder=candidate;break;}
            if(!holder){lastHolder=null;return Vector3.zero;}
            Vector3 point=holder!.physGrabPointPuller?holder.physGrabPointPuller.position:holder.physGrabPointPullerPosition;
            Vector3 distance=point-lastPullPoint,velocity=distance/step,change=velocity-lastPullVelocity;
            bool continuing=holder==lastHolder&&distance.sqrMagnitude<.85f*.85f;
            lastHolder=holder;lastPullPoint=point;lastPullVelocity=continuing?velocity:Vector3.zero;
            if(!continuing||change.sqrMagnitude<.000625f)return Vector3.zero;
            return local*Vector3.ClampMagnitude(change,2.5f);
        }

        private float MotionKick(Vector3 change, float side, float step)
        {
            float magnitude = change.magnitude;
            float threshold = (pillow?3.5f:11f) * step;
            if (magnitude <= threshold || magnitude > 18f) return 0f;
            return VerticalKick(change, side) * (1f - threshold / magnitude) * .45f;
        }

        private Vector2 GrabKick(Quaternion local, float step)
        {
            PhysGrabber? holder = null;
            foreach (PhysGrabber candidate in grab.playerGrabbing)
            {
                if (!candidate) continue;
                holder = candidate;
                break;
            }
            if (!holder)
            {
                lastHolder = null;
                return Vector2.zero;
            }

            Vector3 point = holder!.physGrabPointPullerPosition;
            Vector3 distance = point - lastPullPoint;
            Vector3 velocity = distance / step;
            Vector3 change = velocity - lastPullVelocity;
            bool continuing = holder == lastHolder && distance.sqrMagnitude < .85f * .85f;
            lastHolder = holder;
            lastPullPoint = point;
            lastPullVelocity = continuing ? velocity : Vector3.zero;
            float minimumSpeed=pillow?.65f:2.6f,minimumChange=pillow?.35f:1.35f;
            if (!continuing || velocity.sqrMagnitude < minimumSpeed * minimumSpeed || change.sqrMagnitude < minimumChange * minimumChange)
                return Vector2.zero;

            // The game's heavy-object grab spring can absorb a sharp turn before it reaches the rigidbody.
            Vector3 impulse = local * Vector3.ClampMagnitude(change, 5f) * .55f;
            return new Vector2(VerticalKick(impulse, -.7f), VerticalKick(impulse, .7f));
        }

        private static float VerticalKick(Vector3 change, float side) => -change.y + .6f * change.z + side * change.x;

        private void OnCollisionEnter(Collision collision)
        {
            float impact = Mathf.Min(collision.relativeVelocity.magnitude, collision.impulse.magnitude / body.mass);
            if (impact <= .40f || collision.contactCount == 0) return;
            QueueImpact(collision.GetContact(0).point, Mathf.Min(1.9f, (impact - .40f) * .68f));
        }

        internal void OnDurabilityLost(Vector3 contact, float fraction) =>
            QueueImpact(contact, Mathf.Lerp(1.35f, 1.85f, fraction * 5f));

        private void QueueImpact(Vector3 contact, float strength)
        {
            float x = visuals.InverseTransformPoint(contact).x;
            float bias = .25f * Mathf.Clamp(x / .55f, -1f, 1f);
            impactKick = Vector2.Max(impactKick, strength * new Vector2(1f - bias, 1f + bias));
        }

        private void LateUpdate()
        {
            float alpha = (Time.time - Time.fixedTime) / Time.fixedDeltaTime;
            if(pillow)
            {
                Vector3 left=Vector3.Lerp(previousPillowLeft,pillowLeft,alpha)*PillowBreastMotion.VisualMultiplier;
                Vector3 right=Vector3.Lerp(previousPillowRight,pillowRight,alpha)*PillowBreastMotion.VisualMultiplier;
                bool changed=flex&&flex!.Revision!=drawnFlexRevision;
                if(left.Equals(drawnPillowLeft)&&right.Equals(drawnPillowRight)&&!changed)return;
                sheet??=new SheetMesh(visuals.GetComponentsInChildren<MeshFilter>().Single(),shape,true);
                sheet.DrawPillow(left,right,flex?flex!.Shape:default);
                drawnPillowLeft=left;drawnPillowRight=right;if(flex)drawnFlexRevision=flex!.Revision;
                return;
            }
            Vector2 draw = Vector2.Lerp(previousOffset, offset, alpha) * SheetSwayShape.VisualMultiplier;
            bool bodyChanged=flex && flex!.Revision!=drawnFlexRevision;
            if (draw.Equals(drawnOffset) && !bodyChanged) return;
            if (!bodyChanged && !draw.Equals(Vector2.zero) && (draw - drawnOffset).sqrMagnitude < 1e-9f) return;

            sheet ??= new SheetMesh(visuals.GetComponentsInChildren<MeshFilter>().Single(), shape,pillow);
            sheet.Draw(draw,flex?flex!.Shape:default);
            drawnOffset = draw;
            if(flex)drawnFlexRevision=flex!.Revision;
        }

        private sealed class SheetMesh
        {
            private readonly Mesh mesh;
            private readonly Vector3[] points, normals, restPoints, restNormals;
            private readonly Vector4[] tangents, restTangents;
            private readonly List<WeightedVertex> region = new List<WeightedVertex>();
            private readonly bool wholeSheet;
            private readonly Vector4[]? leftWeights,rightWeights;

            internal SheetMesh(MeshFilter filter, SheetSwayShape shape,bool whole)
            {
                wholeSheet=whole;
                mesh = Instantiate(filter.sharedMesh);
                mesh.MarkDynamic();
                filter.sharedMesh = mesh;
                restPoints = mesh.vertices;
                restNormals = mesh.normals;
                restTangents = mesh.tangents;
                points = (Vector3[])restPoints.Clone();
                normals = (Vector3[])restNormals.Clone();
                tangents = (Vector4[])restTangents.Clone();
                if(wholeSheet){leftWeights=new Vector4[restPoints.Length];rightWeights=new Vector4[restPoints.Length];}
                for (int i = 0; i < restPoints.Length; i++)
                {
                    Vector4 left = shape.WeightAt(restPoints[i] - shape.LeftCenter);
                    Vector4 right = shape.WeightAt(restPoints[i] - shape.RightCenter);
                    if(wholeSheet){leftWeights![i]=left;rightWeights![i]=right;}
                    else if (left.w > 0f || right.w > 0f) region.Add(new WeightedVertex(i, left, right));
                }
            }

            internal void Draw(Vector2 pose,PillowBendShape bend=default)
            {
                if(wholeSheet)
                    for(int i=0;i<restPoints.Length;i++)Apply(i,pose.x*leftWeights![i]+pose.y*rightWeights![i],bend);
                else foreach (WeightedVertex vertex in region)
                {
                    int i = vertex.Index;
                    Vector4 field = pose.x * vertex.Left + pose.y * vertex.Right;
                    Apply(i,field,default);
                }
                mesh.vertices = points;
                mesh.normals = normals;
                mesh.tangents = tangents;
                if(wholeSheet)mesh.RecalculateBounds();
            }

            internal void DrawPillow(Vector3 left,Vector3 right,PillowBendShape bend)
            {
                for(int i=0;i<restPoints.Length;i++)
                {
                    PillowBreastMotion.Deform(restPoints[i],restNormals[i],restTangents[i],left,right,leftWeights![i],rightWeights![i],out var point,out var normal,out var tangent);
                    bend.Deform(point,normal,tangent,out points[i],out normals[i],out tangents[i]);
                }
                mesh.vertices=points;mesh.normals=normals;mesh.tangents=tangents;mesh.RecalculateBounds();
            }

            private void Apply(int i,Vector4 field,PillowBendShape bend)
            {
                SheetSwayShape.Deform(restPoints[i],restNormals[i],restTangents[i],field,out var point,out var normal,out var tangent);
                bend.Deform(point,normal,tangent,out points[i],out normals[i],out tangents[i]);
            }

            internal void Release() => Destroy(mesh);

            private readonly struct WeightedVertex
            {
                internal readonly int Index;
                internal readonly Vector4 Left, Right;

                internal WeightedVertex(int index, Vector4 left, Vector4 right)
                {
                    Index = index;
                    Left = left;
                    Right = right;
                }
            }
        }
    }
}
