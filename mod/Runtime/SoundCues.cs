using System;
using System.Collections;
using ExitGames.Client.Photon;
using HarmonyLib;
using Photon.Pun;
using UnityEngine;
using REPOLib.Modules;

namespace BoobeesValuables
{
    public sealed class RadioCue : MonoBehaviour
    {
        private const float FadeTime = .15f;
        private const float Volume = .72f;
        private PhysGrabObject grab = null!;
        private PhotonView view = null!;
        private AudioSource source = null!;
        private bool held;
        private int sequence;
        private int lastSender = -1;
        private int lastSequence;
        private float fadeEnds;
        private double nextNoiseAt;

        private void Awake()
        {
            grab = GetComponent<PhysGrabObject>();
            view = GetComponent<PhotonView>();
            source = SpatialAudio.Add(transform.Find("Boobees Visuals").gameObject, BoobeesPlugin.RadioTrack, Volume, 12);
        }

        private void Update()
        {
            if (fadeEnds > 0)
            {
                float remaining = fadeEnds - Time.unscaledTime;
                source.volume = Volume * Mathf.Clamp01(remaining / FadeTime);
                if (remaining <= 0)
                {
                    source.Stop();
                    fadeEnds = 0;
                }
            }

            bool multiplayer = SemiFunc.IsMultiplayer();
            if (multiplayer && (!PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient || view.ViewID == 0))
                return;
            bool grabbed = false;
            foreach (var holder in grab.playerGrabbing)
            {
                if (holder != null) { grabbed = true; break; }
            }

            if (grabbed != held)
            {
                Apply(grabbed, 0);
                if (multiplayer)
                    BoobeesPlugin.RadioEvent.RaiseEvent(
                        new object[] { view.ViewID, ++sequence, grabbed, PhotonNetwork.Time },
                        NetworkingEvents.RaiseOthers, SendOptions.SendReliable);
            }

            if (grabbed && source.isPlaying)
                ValuableNoise.ReportPeriodically(source.transform.position, ValuableNoise.RadioRadius, ref nextNoiseAt);
        }

        private void Apply(bool grabbed, double elapsed)
        {
            held = grabbed;
            if (!grabbed)
            {
                if (source.isPlaying) fadeEnds = Time.unscaledTime + FadeTime;
                return;
            }

            fadeEnds = 0;
            source.Stop();
            source.volume = Volume;
            if (elapsed >= source.clip.length) return;
            source.timeSamples = Mathf.Clamp((int)(elapsed * source.clip.frequency), 0, source.clip.samples - 1);
            source.Play();
        }

        internal static void Receive(EventData data)
        {
            if (!PhotonNetwork.InRoom || PhotonNetwork.MasterClient == null ||
                data.Sender != PhotonNetwork.MasterClient.ActorNumber ||
                !(data.CustomData is object[] values) || values.Length != 4 ||
                !(values[0] is int id) || !(values[1] is int sequence) ||
                !(values[2] is bool grabbed) || !(values[3] is double sent)) return;

            PhotonView view = PhotonView.Find(id);
            if (view == null || !view.TryGetComponent(out RadioCue cue)) return;
            if (cue.lastSender == data.Sender && sequence <= cue.lastSequence) return;
            cue.lastSender = data.Sender;
            cue.lastSequence = sequence;
            if (cue.held != grabbed)
                cue.Apply(grabbed, Math.Max(0, PhotonNetwork.Time - sent));
        }
    }

    public sealed class DamageCue : MonoBehaviour
    {
        private AudioSource? previous;

        internal void PlayAt(Vector3 position)
        {
            if (previous != null && previous.isPlaying)
            {
                var fade = previous.gameObject.AddComponent<CueTail>();
                fade.StartCoroutine(fade.EndEarly(previous));
            }
            GameObject emitter = new GameObject("Boobees ara ara");
            emitter.transform.position = position;
            previous = SpatialAudio.Add(emitter, BoobeesPlugin.BeeTrack, .60f, 15);
            previous.Play();
            Destroy(emitter, BoobeesPlugin.BeeTrack.length + .1f);
            ValuableNoise.Report(position, ValuableNoise.StatueRadius);
        }
    }

    internal sealed class CueTail : MonoBehaviour
    {
        internal IEnumerator EndEarly(AudioSource source)
        {
            const float span = .045f;
            float start = Time.unscaledTime;
            float volume = source.volume;
            while (source != null && Time.unscaledTime < start + span)
            {
                source.volume = volume * (1 - (Time.unscaledTime - start) / span);
                yield return null;
            }
            Destroy(gameObject);
        }
    }

    internal static class SpatialAudio
    {
        internal static AudioSource Add(GameObject root, AudioClip clip, float volume, float distance)
        {
            var source = root.AddComponent<AudioSource>();
            source.clip = clip;
            source.playOnAwake = false;
            source.loop = false;
            source.volume = volume;
            source.spatialBlend = 1;
            source.minDistance = 1;
            source.maxDistance = distance;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.dopplerLevel = 0;
            return source;
        }
    }

    [HarmonyPatch(typeof(PhysGrabObjectImpactDetector), "BreakRPC")]
    internal static class DamageCuePatch
    {
        private static readonly AccessTools.FieldRef<ValuableObject, float> CurrentValue =
            AccessTools.FieldRefAccess<ValuableObject, float>("dollarValueCurrent");

        private static void Prefix(PhysGrabObjectImpactDetector __instance, float __0, Vector3 __1, bool __3,
            out DamageSnapshot __state)
        {
            __state = default;
            if (!__3 || __0 <= 0 || !__instance.TryGetComponent(out DamageCue cue) ||
                !__instance.TryGetComponent(out ValuableObject valuable)) return;

            __state = new DamageSnapshot(cue, valuable, CurrentValue(valuable),
                __instance.transform.Find("Boobees Visuals").position, __1);
        }

        private static void Postfix(DamageSnapshot __state)
        {
            if (__state.Cue is null || __state.Valuable is null) return;
            float loss = __state.Before - CurrentValue(__state.Valuable);
            if (loss <= 0f) return;

            __state.Cue.PlayAt(__state.Position);
            if (__state.Cue && __state.Cue.TryGetComponent(out BooBeeSway sway))
                sway.OnDurabilityLost(__state.Contact, loss / Mathf.Max(1f, __state.Before));
        }

        private readonly struct DamageSnapshot
        {
            internal readonly DamageCue? Cue;
            internal readonly ValuableObject? Valuable;
            internal readonly float Before;
            internal readonly Vector3 Position, Contact;
            internal DamageSnapshot(DamageCue cue, ValuableObject valuable, float before, Vector3 position, Vector3 contact)
            {
                Cue = cue;
                Valuable = valuable;
                Before = before;
                Position = position;
                Contact = contact;
            }
        }
    }
}
