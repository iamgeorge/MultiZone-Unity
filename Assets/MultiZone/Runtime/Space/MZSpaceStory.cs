using System;
using System.Collections.Generic;
using UnityEngine;

namespace MultiZone.View
{
    /// <summary>
    /// MultiZone Part 2 on the spatial system. Alice is the person using it, and her desk is open. Then:
    /// 1. Bob shares his zone "Code review" with her. The AI agent asks where it should go in her room and suggests a
    ///    spot beside her desk. She accepts, or places it herself, and the agent notes which side she chose.
    /// 2. Carol shares "Talk prep" with Alice and Bob. The agent suggests the side Alice used last time.
    /// 3. Carol's talk outline says 15 minutes and Alice's email says 10, so the agent (the mediator's rule 1) tells
    ///    Alice privately and offers to share her email.
    /// 4. The agent offers to share Alice's slides into Bob's zone, which Bob asked for.
    /// After that everything is free to use, as in Part 1. Shared zones only appear where Alice puts them: the agent
    /// suggests, and she decides (receiver-centered sharing).
    /// </summary>
    public sealed class MZSpaceStory : MonoBehaviour
    {
        /// <summary>
        /// The pause, in seconds, after each answer to the agent before it says anything new, so every step has room
        /// to land in the demo. Bob's share also comes this long after the scene starts.
        /// </summary>
        public const float MessageGap = 15f;
        /// <summary>Seconds before Bob shares, between the two shares, and before the slides offer.</summary>
        public const float FirstShareAfter = MessageGap, NextShareAfter = MessageGap, SlidesAfter = MessageGap;
        /// <summary>When Alice places Bob's zone herself, Carol shares after her first move of it, or after this long.</summary>
        public const float WaitForMove = 12f;
        /// <summary>How far around the eye from the desk a suggested spot is, in degrees.</summary>
        public const float SideAngle = 40f;

        public enum Beat { BobShares, BobArriving, CarolShares, CarolArriving, Conflict, Slides, Free }

        /// <summary>The step the story is on. Tests read it.</summary>
        public Beat Current { get; private set; }

        /// <summary>For tests: no waiting between steps.</summary>
        public bool SkipWaits { get; set; }

        /// <summary>Where Alice puts shared zones, as the agent learned it: -1 left of her desk, +1 right, 0 not yet known.</summary>
        public int LearnedSide { get; private set; }

        /// <summary>The ids of Bob's and Carol's shared zones, once they exist.</summary>
        public string BobZone { get; private set; }
        public string CarolZone { get; private set; }

        MZSpaceWorld world;
        float at;
        readonly Queue<Action> waiting = new Queue<Action>();
        readonly List<MZCard> cards = new List<MZCard>();
        string watchingMove, learnedFrom;
        float conflictSince = -1f, quietUntil;
        bool wasShowing;

        public void Begin(MZSpaceWorld w)
        {
            world = w;
            Current = Beat.BobShares;
            at = Time.unscaledTime + FirstShareAfter;
            world.ZoneArrived += OnArrived;
            world.ZoneMovedByViewer += OnMoved;
            if (world.Mediator != null) world.Mediator.CardSent += OnCard;
        }

        void OnDestroy()
        {
            if (world == null) return;
            world.ZoneArrived -= OnArrived;
            world.ZoneMovedByViewer -= OnMoved;
            if (world.Mediator != null) world.Mediator.CardSent -= OnCard;
        }

        bool Due => SkipWaits || Time.unscaledTime >= at;

        void Wait(float seconds) => at = Time.unscaledTime + seconds;

        void Update()
        {
            if (world == null || world.Agent == null) return;
            // One message at a time: the next one waits until the bubble is closed, and then MessageGap more.
            bool showing = world.Agent.IsShowing;
            if (wasShowing && !showing) quietUntil = Time.unscaledTime + MessageGap;
            wasShowing = showing;
            if (!showing && (SkipWaits || Time.unscaledTime >= quietUntil))
            {
                if (waiting.Count > 0) waiting.Dequeue()();
                else ShowReadyCard();
                wasShowing = world.Agent.IsShowing;
            }
            switch (Current)
            {
                case Beat.BobShares:
                    if (Due) { BobShares(); Current = Beat.BobArriving; }
                    break;
                case Beat.CarolShares:
                    if (Due && watchingMove == null) { CarolShares(); Current = Beat.CarolArriving; }
                    else if (watchingMove != null && Time.unscaledTime >= at + WaitForMove) watchingMove = null;
                    break;
                case Beat.Conflict:
                    // If the agent has nothing to say about Carol's zone, the story goes on after a while.
                    if (conflictSince < 0f) conflictSince = Time.unscaledTime;
                    if (cards.Count == 0 && !world.Agent.IsShowing && waiting.Count == 0 && (SkipWaits || Time.unscaledTime - conflictSince > 8f)) AfterConflict();
                    break;
                case Beat.Slides:
                    if (Due && !world.Agent.IsShowing && waiting.Count == 0) { OfferSlides(); Current = Beat.Free; }
                    break;
            }
        }

        // ------------------------------------------------------------------ Bob and Carol share

        void BobShares() => BobZone = ShareCodeReview(world.State);

        void CarolShares() => CarolZone = ShareTalkPrep(world.State);

        /// <summary>Bob makes his zone "Code review" with three of his windows and shares it with Alice. Returns its id.</summary>
        public static string ShareCodeReview(MZTeamState s)
        {
            var z = s.CreateZone(MZIds.Bob, "Code review");
            if (z == null) return null;
            s.TryMove(MZIds.Bob, MZIds.BobCode, z.id, 0);
            s.TryMove(MZIds.Bob, MZIds.BobGithub, z.id, 1);
            s.TryMove(MZIds.Bob, MZIds.BobScreens, z.id, 2);
            s.SetZoneMembers(MZIds.Bob, z.id, new[] { MZIds.Bob, MZIds.Alice });
            return z.id;
        }

        /// <summary>Carol makes her zone "Talk prep" with three of her windows and shares it with Alice and Bob. Returns its id.</summary>
        public static string ShareTalkPrep(MZTeamState s)
        {
            var z = s.CreateZone(MZIds.Carol, "Talk prep");
            if (z == null) return null;
            s.TryMove(MZIds.Carol, MZIds.CarolOutline, z.id, 0);
            s.TryMove(MZIds.Carol, MZIds.CarolSheet, z.id, 1);
            s.TryMove(MZIds.Carol, MZIds.CarolChat, z.id, 2);
            s.SetZoneMembers(MZIds.Carol, z.id, new[] { MZIds.Carol, MZIds.Alice, MZIds.Bob });
            return z.id;
        }

        // ------------------------------------------------------------------ where a shared zone lands

        /// <summary>A shared zone reached Alice. The agent asks where it goes; the question is worded when it shows.</summary>
        void OnArrived(string zoneId)
        {
            waiting.Enqueue(() => AskWhere(zoneId));
        }

        void AskWhere(string zoneId)
        {
            var s = world.State;
            var z = s.Zone(zoneId);
            if (z == null || !world.IsPending(zoneId)) return;
            string sharer = s.UserName(s.ControllerOf(z));
            var others = new List<string>();
            foreach (var id in s.AudienceOf(z)) if (id != world.Viewer && id != s.ControllerOf(z)) others.Add(s.UserName(id));
            string with = others.Count == 0 ? "with you" : "with you and " + string.Join(" and ", others);
            int side = LearnedSide != 0 ? LearnedSide : 1;
            Vector3 spot = SpotBeside(side, out side);
            string where = side < 0 ? "on your left" : "on your right";
            string why = LearnedSide != 0 && learnedFrom != null ? ", where you put " + learnedFrom : "";
            world.Agent.Say(sharer + " shared " + z.title + " " + with + ". Put it " + where + why + "?",
                ("Put it there", () => { world.PlaceArrival(zoneId, spot); Learn(side, z.title); Placed(zoneId, false); }),
                ("I'll place it", () =>
                {
                    world.PlaceArrival(zoneId, world.Ahead(MZSpaceMenu.ZoneDistance) + Vector3.up * 0.1f);
                    watchingMove = zoneId;
                    world.Toast("Move it with the bar under it.");
                    Placed(zoneId, true);
                }));
        }

        void Placed(string zoneId, bool byHand)
        {
            if (zoneId == BobZone)
            {
                Current = Beat.CarolShares;
                Wait(NextShareAfter);
            }
            else if (zoneId == CarolZone)
            {
                Current = Beat.Conflict;
            }
        }

        /// <summary>Alice moved a zone. If it is one she chose to place herself, the side she put it on is learned.</summary>
        void OnMoved(string zoneId)
        {
            if (zoneId != watchingMove) return;
            watchingMove = null;
            int side = SideOf(zoneId);
            var z = world.State.Zone(zoneId);
            if (side != 0) Learn(side, z != null ? z.title : null);
        }

        void Learn(int side, string title)
        {
            LearnedSide = side;
            learnedFrom = title;
        }

        /// <summary>Which side of Alice's desk a zone is on, seen from her: -1 left, +1 right, 0 about in line with it.</summary>
        int SideOf(string zoneId)
        {
            var zone = world.ZoneFor(zoneId);
            var desk = world.ZoneFor(MZSimpleScenario.StoryDesk);
            if (zone == null) return 0;
            Vector3 eye = world.Eye;
            Vector3 deskDir = desk != null ? desk.transform.position - eye : world.Ahead(1f) - eye;
            Vector3 dir = zone.transform.position - eye;
            deskDir.y = 0f;
            dir.y = 0f;
            float angle = Vector3.SignedAngle(deskDir, dir, Vector3.up);
            if (Mathf.Abs(angle) < 12f) return 0;
            return angle > 0f ? 1 : -1;
        }

        /// <summary>
        /// A free spot beside the desk, on the preferred side if there is room there (no zone within 0.6 m), else
        /// farther out on that side, else on the other side. The side used comes back in usedSide.
        /// </summary>
        Vector3 SpotBeside(int side, out int usedSide)
        {
            foreach (int s in new[] { side, -side })
                for (int ring = 1; ring <= 2; ring++)
                {
                    Vector3 p = Around(s * SideAngle * ring);
                    if (IsFree(p)) { usedSide = s; return p; }
                }
            usedSide = side;
            return Around(side * SideAngle) + Vector3.up * 0.3f;
        }

        Vector3 Around(float degrees)
        {
            Vector3 eye = world.Eye;
            var desk = world.ZoneFor(MZSimpleScenario.StoryDesk);
            Vector3 dir = desk != null ? desk.transform.position - eye : world.Ahead(1f) - eye;
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-6f) dir = Vector3.forward;
            dir = Quaternion.AngleAxis(degrees, Vector3.up) * dir.normalized;
            return eye + dir * MZSpaceMenu.ZoneDistance + Vector3.down * 0.08f;
        }

        bool IsFree(Vector3 p)
        {
            foreach (var z in world.Zones)
                if (z != null && Vector3.Distance(z.transform.position, p) < 0.6f) return false;
            return true;
        }

        // ------------------------------------------------------------------ the agent's notices

        /// <summary>A mediator line for Alice. It waits until the zone it is about has a place in her room.</summary>
        void OnCard(MZCard card)
        {
            if (card == null || card.recipient != world.Viewer) return;
            if (!cards.Contains(card)) cards.Add(card);
        }

        void ShowReadyCard()
        {
            for (int i = 0; i < cards.Count; i++)
            {
                var card = cards[i];
                if (card.state != MZCardState.Open) { cards.RemoveAt(i); i--; continue; }
                var other = world.State.ZoneOf(card.otherAppId);
                if (other != null && world.IsPending(other.id)) continue;
                cards.RemoveAt(i);
                var choices = new List<(string, Action)>();
                foreach (var b in card.buttons)
                {
                    var button = b;
                    choices.Add((button.label, () =>
                    {
                        world.Mediator.Press(card.id, button.Action, world.Viewer);
                        AfterConflict();
                    }));
                }
                if (choices.Count == 0) choices.Add(("OK", AfterConflict));
                world.Agent.Say(card.text, choices.ToArray());
                return;
            }
        }

        void AfterConflict()
        {
            if (Current != Beat.Conflict) return;
            Current = Beat.Slides;
            Wait(SlidesAfter);
        }

        void OfferSlides()
        {
            var s = world.State;
            var zone = BobZone != null ? s.Zone(BobZone) : null;
            if (zone == null || !s.CanSee(world.Viewer, zone) || s.ZoneOf("app_slides")?.id == BobZone) return;
            world.Agent.Say("Bob asked for your slides in Code review. Share your Slides there?",
                ("Share Slides", () => s.TryMove(world.Viewer, "app_slides", BobZone, -1)),
                ("Not now", null));
        }
    }
}
