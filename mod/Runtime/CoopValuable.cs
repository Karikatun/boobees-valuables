using System;
using System.Collections;
using Photon.Pun;
using UnityEngine;

namespace BoobeesValuables
{
    public enum CoopKind { Box, Camera, Throne, Bidons, Pillow }

    public sealed class CoopValuable : MonoBehaviourPun
    {
        public CoopKind Kind;
        public Transform? Lid;
        public Transform? PopBee;
        public Transform? Spring;
        public float PopTravel=.48f;
        public float SpringClosedScale=.08f;
        public Vector3 PrintSocket;
        public BooLiquidVolume[] Cups = Array.Empty<BooLiquidVolume>();
        private readonly BooBoxGate box = new BooBoxGate();
        private readonly PhotoBudget photos = new PhotoBudget();
        private readonly DamageVoiceGate voice = new DamageVoiceGate();
        private ValuableObject value = null!;
        private PhysGrabObject grab = null!;
        private CoopFeedback feedback = null!;
        private BooBeeSway? sheetSway;
        private PlayerAvatar? lastCarrier;
        private Quaternion lidClosed;
        private Vector3 beeClosed, springClosed;
        private Vector3 springScale;
        private bool opened;
        private double openedAt;
        private int revision, appliedRevision;
        private float left = 1, right = 1, nextSync;
        private float? pendingValue;
        private bool dirty;
        private bool printPending;
        internal bool BoxOpened=>opened;
        internal double BoxOpenedAt=>openedAt;
        internal double PrintedAt { get; private set; }=-1000;
        internal double LastSpillAt { get; private set; }=-1000;

        private static double Now => SemiFunc.IsMultiplayer() ? PhotonNetwork.Time : Time.timeAsDouble;

        private void Awake()
        {
            value = GetComponent<ValuableObject>(); grab = GetComponent<PhysGrabObject>();feedback=GetComponent<CoopFeedback>();
            if(Kind==CoopKind.Pillow)sheetSway=GetComponent<BooBeeSway>();
            if (Lid) lidClosed = Lid!.localRotation;
            if (PopBee) { beeClosed = PopBee!.localPosition; PopBee.gameObject.SetActive(false); }
            if (Spring)
            {
                springClosed = Spring!.localPosition; springScale = Spring.localScale;
                Spring.gameObject.SetActive(false);
            }
        }

        private void Start()
        {
            // Runtime event listeners must be installed on each spawned instance, not its prefab.
            if (Kind != CoopKind.Throne) return;
            var ball = GetComponent<ValuableCubeBall>();
            var impact = GetComponent<PhysGrabObjectImpactDetector>();
            if (ball && impact)
            {
                impact.onImpactLight.AddListener(ball.SmallBounce);
                impact.onImpactMedium.AddListener(ball.MediumBounce);
                impact.onImpactHeavy.AddListener(ball.BigBounce);
                impact.onImpactLight.AddListener(feedback.ImpactLight);
                impact.onImpactMedium.AddListener(feedback.ImpactMedium);
                impact.onImpactHeavy.AddListener(feedback.ImpactHeavy);
            }
        }

        private void Update()
        {
            if (pendingValue.HasValue && CoopValue.Ready(value))
            { CoopValue.SetCurrent(value, pendingValue.Value); pendingValue = null; }
            AnimateBox();
            if (!SemiFunc.IsMasterClientOrSingleplayer()) return;
            if (Kind == CoopKind.Camera)
            {
                foreach (PhysGrabber holder in grab.playerGrabbing)
                    if (holder && holder.playerAvatar) { lastCarrier = holder.playerAvatar; break; }
            }
            if (Kind == CoopKind.Box && !opened && CoopValue.Ready(value) && box.TryOpen(CoopValue.Current(value), CoopValue.Original(value)))
            {
                opened = true; openedAt = Now; dirty = true; Publish();
                ValuableNoise.Report(transform.position, ValuableNoise.BoxRadius);
            }
            if (Kind == CoopKind.Bidons && Cups.Length == 2 && CoopValue.Ready(value))
            {
                float loss = CupMath.Spill(ref left, Cups[0].Capacity(), Time.deltaTime)
                    + CupMath.Spill(ref right, Cups[1].Capacity(), Time.deltaTime);
                if (loss > 0)
                {
                    // 70% is honey, split evenly; the remaining 30% belongs to the empty vessels.
                    CoopValue.SetCurrent(value, CoopValue.Current(value) - CoopValue.Original(value) * .35f * loss);
                    Cups[0].Remaining = left; Cups[1].Remaining = right; dirty = true;
                    LastSpillAt=Now;
                }
            }
            if (dirty && Time.time >= nextSync) Publish();
        }

        internal void OnDurabilityLost(float before, float after, Vector3 contact)
        {
            if(Kind==CoopKind.Pillow)
            {
                feedback.React(.65f);
                sheetSway?.OnDurabilityLost(contact,(before-after)/Mathf.Max(1f,before));
            }
            if (Kind == CoopKind.Pillow && voice.TryPlay(before,after,Now,1.5))
            {
                AudioClip? clip = CoopFactory.PillowTrack;
                if (clip)
                {
                    var emitter = new GameObject("Boobees yamete kudasai"); emitter.transform.position = contact;
                    SpatialAudio.Add(emitter,clip!, .60f,15).Play(); Destroy(emitter,clip!.length+.1f);
                    ValuableNoise.Report(contact, ValuableNoise.PillowRadius);
                }
            }
            if (!SemiFunc.IsMasterClientOrSingleplayer()) return;
            if (Kind == CoopKind.Camera && lastCarrier)
            {
                if(!printPending){printPending=true;StartCoroutine(PrintAfterPhysics(lastCarrier!));}
            }
            dirty = true;
        }

        private IEnumerator PrintAfterPhysics(PlayerAvatar carrier)
        {
            // Capture after this frame's physics/render work, never inside BreakRPC.
            yield return new WaitForEndOfFrame();
            bool printed = false;
            try
            {
                if(!carrier || !SemiFunc.IsMasterClientOrSingleplayer() || !CoopValue.Ready(value))yield break;
                if(photos.TryPrint(CoopValue.Current(value),Now,()=>CoopFactory.TryPrint(this,carrier),out float remaining))
                {
                    CoopValue.SetCurrent(value,remaining);PrintedAt=Now;dirty=true;Publish();
                    printed = true;
                }
            }
            catch(Exception e){Debug.LogWarning("Boobees photo was not charged: "+e.Message);}
            finally{printPending=false;}
            if (printed)
                ValuableNoise.Report(transform.position, ValuableNoise.CameraRadius);
        }

        private void OnDisable(){StopAllCoroutines();printPending=false;}

        private void Publish()
        {
            if(!CoopValue.Ready(value))return;
            nextSync = Time.time + .2f;
            if(SemiFunc.IsMultiplayer() && (!PhotonNetwork.InRoom || photonView.ViewID==0))return;
            dirty=false;
            if (!SemiFunc.IsMultiplayer() || !PhotonNetwork.InRoom || photonView.ViewID == 0) return;
            // Replace only this component's snapshot; never clear native durability/physics RPCs.
            PhotonNetwork.RemoveBufferedRPCs(photonView.ViewID,nameof(CoopStateRPC),null);
            photonView.RPC(nameof(CoopStateRPC),RpcTarget.OthersBuffered,++revision,CoopValue.Current(value),opened,openedAt,left,right,PrintedAt,LastSpillAt);
        }

        [PunRPC]
        private void CoopStateRPC(int serial, float current, bool boxOpen, double epoch, float cupLeft, float cupRight, double printAt, double spillAt, PhotonMessageInfo info)
        {
            if (!SemiFunc.MasterOnlyRPC(info) || serial <= appliedRevision || float.IsNaN(current) || float.IsInfinity(current) ||
                !ValidFraction(cupLeft) || !ValidFraction(cupRight) || double.IsNaN(printAt) || double.IsInfinity(printAt) || double.IsNaN(spillAt) || double.IsInfinity(spillAt)) return;
            appliedRevision = serial; revision = Math.Max(revision,serial);
            opened = boxOpen; openedAt = epoch; left = cupLeft; right = cupRight;
            PrintedAt=printAt;LastSpillAt=spillAt;
            if (CoopValue.Ready(value)) CoopValue.SetCurrent(value,current); else pendingValue = current;
            if (Cups.Length == 2) { Cups[0].Remaining=left; Cups[1].Remaining=right; }
        }

        private static bool ValidFraction(float f) => !float.IsNaN(f) && f >= 0 && f <= 1;

        private void AnimateBox()
        {
            if (Kind != CoopKind.Box || !opened) return;
            float age = (float)Math.Max(0,Now-openedAt);
            float lift = 1-Mathf.Exp(-age*9)*Mathf.Cos(age*19);
            if (Lid) Lid!.localRotation = lidClosed*Quaternion.Euler(Mathf.Clamp(lift,0,1.15f)*105,0,0);
            if (PopBee)
            {
                PopBee!.gameObject.SetActive(true);
                PopBee.localPosition = beeClosed+Vector3.up*(PopTravel*lift);
                PopBee.localRotation = Quaternion.Euler(0,0,Mathf.Sin(age*17)*Mathf.Exp(-age*1.8f)*14);
            }
            if (Spring)
            {
                Spring!.gameObject.SetActive(true);
                Spring.localPosition = springClosed;
                Spring.localScale = Vector3.Scale(springScale,new Vector3(1,Mathf.Max(.08f,Mathf.LerpUnclamped(SpringClosedScale,1,lift)),1));
            }
        }
    }
}
