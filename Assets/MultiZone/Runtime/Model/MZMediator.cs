using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace MultiZone
{
    /// <summary>
    /// Full: the mediator of the 17-step demo, with coral cards and all four rules. Simple: the agent of the simple
    /// demo, which speaks one short line in a bubble. It uses the two line templates of rule 1,
    /// and the simple seed never triggers rules 2 to 4.
    /// </summary>
    public enum MZMediatorStyle { Full, Simple }

    /// <summary>
    /// The AI mediator. It listens to public team events, checks private windows against public
    /// content, and sends a card only to the owner of the private window. It never decides for the team.
    /// Card, comparison zone, and Decisions window buttons are handled here; views only call the Press methods.
    /// </summary>
    public sealed class MZMediator
    {
        public MZTeamState State { get; private set; }

        /// <summary>Full for the 17-step demo, Simple for the simple demo. MZStory sets it from its script.</summary>
        public MZMediatorStyle Style { get; set; } = MZMediatorStyle.Full;
        bool Simple => Style == MZMediatorStyle.Simple;

        /// <summary>Raised when a card is sent or a snoozed card opens again.</summary>
        public event Action<MZCard> CardSent;

        public MZMediator(MZTeamState state) { Attach(state); }

        public void Attach(MZTeamState state)
        {
            Detach();
            State = state;
            if (State != null) State.EventRaised += OnEvent;
        }

        public void Detach()
        {
            if (State != null) State.EventRaised -= OnEvent;
            State = null;
        }

        public List<MZCard> CardsFor(string userId, bool openOnly = true) => State != null ? State.CardsFor(userId, openOnly) : new List<MZCard>();

        // ------------------------------------------------------------------ event handling

        void OnEvent(MZEvent e)
        {
            try
            {
                switch (e.kind)
                {
                    case MZEventKind.AppShared:
                        RuleFacts(State.App(e.appId), null);
                        break;
                    case MZEventKind.AppChanged:
                        RuleFacts(State.App(e.appId), e.topicKey);
                        break;
                    case MZEventKind.Said:
                        if (!string.IsNullOrEmpty(e.tag) && e.tag.StartsWith(MZIds.NeedTagPrefix, StringComparison.Ordinal))
                            RuleSpokenNeed(e.actorId, e.text, e.tag.Substring(MZIds.NeedTagPrefix.Length));
                        break;
                    case MZEventKind.PlanConfirmed:
                        if (State.Plan.planConfirmed) RulePlanDrift();
                        break;
                    case MZEventKind.PlanItemChanged:
                        if (State.Plan.planConfirmed) RulePlanDrift();
                        break;
                    case MZEventKind.DecisionConfirmed:
                        if (e.complete) RuleFollowThrough(State.Plan.Decision(e.decisionId));
                        break;
                    case MZEventKind.ProgressCheckDue:
                        State.PostProgressCheck();
                        break;
                }
                switch (e.kind)
                {
                    case MZEventKind.AppShared:
                    case MZEventKind.AppUnshared:
                    case MZEventKind.AppMoved:
                    case MZEventKind.AppChanged:
                    case MZEventKind.ComparisonOpened:
                    case MZEventKind.ComparisonSettled:
                    case MZEventKind.ComparisonClosed:
                        RecheckOpenCards();
                        break;
                }
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
        }

        /// <summary>
        /// While a comparison zone for a topic is open and not settled, or the team said it will handle it,
        /// rule 1 sends no new cards on that topic. The team is already looking at it together. The hold lives on the
        /// zone, so it ends when the zone closes: the team has finished comparing, and the mediator reads again.
        /// </summary>
        bool IsHeld(string key)
        {
            var z = State.ComparisonFor(key);
            return z != null && (!z.settled || z.handledByTeam);
        }

        // ------------------------------------------------------------------ rule 1: fact disagreement

        void RuleFacts(MZApp pub, string onlyKey)
        {
            if (pub == null) return;
            var pubZone = State.ZoneOf(pub.id);
            if (pubZone == null || pubZone.kind == MZZoneKind.Private || !State.MaySendCardsAbout(pubZone)) return;
            if (!State.IsUser(pub.owner)) return;

            foreach (var f in pub.facts)
            {
                if (onlyKey != null && f.key != onlyKey) continue;
                if (IsHeld(f.key)) continue;
                foreach (var other in State.Apps)
                {
                    if (other == pub || other.owner == pub.owner || !State.IsUser(other.owner)) continue;
                    var g = other.Fact(f.key);
                    if (g == null) continue;
                    var oz = State.ZoneOf(other.id);
                    if (!State.MaySendCardsAbout(oz)) continue;
                    string recipient = other.owner;
                    bool candidate = oz.kind == MZZoneKind.Private
                        ? oz.owner == recipient
                        : State.CanSee(recipient, oz) && !State.CanSee(pub.owner, oz);
                    if (!candidate) continue;
                    if (!State.IsPublicTo(recipient, pub)) continue;
                    if (!Disagree(f, g)) continue;

                    if (Simple)
                    {
                        // A line is only ever about a private window. A window that is already shared somewhere
                        // would get a line that closes at once, because a line closes when its window is shared.
                        if (oz.kind != MZZoneKind.Private) continue;
                        if (other.role == MZAppRole.Source && IsOlder(g.date, f.date)) continue;
                        var kind = other.role == MZAppRole.Source ? MZCardKind.Share : MZCardKind.Conflict;
                        // A card that comes back keeps the shared value it was first made with.
                        float first = FirstOtherNumber(recipient, other.id, pub.id, f.key, f.number);
                        Send(kind, 1, recipient, other.id, pub.id, f.key, SimpleLineText(recipient, kind, pub, f, other, g, first), ShareTarget(pubZone), "", "", f.number);
                        continue;
                    }
                    if (other.role == MZAppRole.Source)
                    {
                        if (IsOlder(g.date, f.date)) continue;
                        Send(MZCardKind.Share, 1, recipient, other.id, pub.id, f.key, RuleFactsText(recipient, pub, f, other, g), ShareTarget(pubZone), "", "");
                    }
                    else
                    {
                        Send(MZCardKind.Conflict, 1, recipient, other.id, pub.id, f.key, RuleFactsText(recipient, pub, f, other, g), "", "", "");
                    }
                }
            }
        }

        /// <summary>
        /// Rule 1 card text: "Carol's Talk outline, shared in the Project team zone, says "...". Your Demo plan says
        /// "...". These do not match." A Share card ends with why sharing helps instead. Null when a piece may not be quoted.
        /// </summary>
        string RuleFactsText(string recipient, MZApp pub, MZFact f, MZApp other, MZFact g)
        {
            var pubZone = State.ZoneOf(pub.id);
            string ending = other.role == MZAppRole.Source ? "\". Sharing it could help the team settle this." : "\". These do not match.";
            return ComposeText(recipient,
                P(State.UserName(pub.owner) + "'s "), Q(pub, pub.title), P(", shared in " + State.ZoneLabel(pubZone) + ", says \""), Q(pub, f.text),
                P("\". Your "), Q(other, other.title), P(" says \""), Q(other, g.text), P(ending));
        }

        /// <summary>
        /// The simple demo's line for rule 1. While the shared value is still the one the card
        /// was first made with: "The shared talk outline says 15 minutes. Your email says 10. Share your email?" After
        /// the shared value changed, on a Conflict card: "The shared talk outline now says 10 minutes. Your demo plan
        /// still says 20." Every name and number is its own quoted piece, so each passes MayQuote. The line names
        /// documents, never people. Null when a piece may not be quoted.
        /// </summary>
        string SimpleLineText(string recipient, MZCardKind kind, MZApp pub, MZFact f, MZApp other, MZFact g, float first)
        {
            string unit = MZWording.LongUnit(f.key);
            string afterShared = string.IsNullOrEmpty(unit) ? ". Your " : " " + unit + ". Your ";
            if (UsesChangeTemplate(kind, first, f.number))
                return ComposeText(recipient,
                    P("The shared "), Q(pub, pub.ShortLabel), P(" now says "), Q(pub, MZWording.Num(f.number)), P(afterShared),
                    Q(other, other.ShortLabel), P(" still says "), Q(other, MZWording.Num(g.number)), P("."));
            return ComposeText(recipient,
                P("The shared "), Q(pub, pub.ShortLabel), P(" says "), Q(pub, MZWording.Num(f.number)), P(afterShared),
                Q(other, other.ShortLabel), P(" says "), Q(other, MZWording.Num(g.number)), P(". Share your "), Q(other, other.ShortLabel), P("?"));
        }

        /// <summary>The "now ... still" template is for a Conflict card whose shared value changed since the card was first made.</summary>
        static bool UsesChangeTemplate(MZCardKind kind, float first, float now) =>
            kind == MZCardKind.Conflict && !float.IsNaN(first) && !MZNumber.Same(first, now);

        /// <summary>The shared value an earlier card for the same pair of windows was first made with, or the given value for a new card.</summary>
        float FirstOtherNumber(string recipient, string anchorId, string otherId, string topicKey, float fallback)
        {
            foreach (var c in State.Cards)
                if (c.recipient == recipient && c.anchorAppId == anchorId && c.otherAppId == otherId && c.topicKey == topicKey && !float.IsNaN(c.firstOtherNumber))
                    return c.firstOtherNumber;
            return fallback;
        }

        /// <summary>Value against Value: the numbers differ. Value against Limit: the value is above the limit.</summary>
        public static bool Disagree(MZFact a, MZFact b)
        {
            if (a == null || b == null) return false;
            if (a.kind == MZFactKind.Value && b.kind == MZFactKind.Limit) return a.number > b.number + MZNumber.Epsilon;
            if (a.kind == MZFactKind.Limit && b.kind == MZFactKind.Value) return b.number > a.number + MZNumber.Epsilon;
            return !MZNumber.Same(a.number, b.number);
        }

        /// <summary>True when both dates are known and the first is older. Dates are "MM-DD" strings.</summary>
        static bool IsOlder(string date, string than) =>
            !string.IsNullOrEmpty(date) && !string.IsNullOrEmpty(than) && string.CompareOrdinal(date, than) < 0;

        static string ShareTarget(MZZone pubZone)
        {
            if (pubZone.kind == MZZoneKind.Team || pubZone.kind == MZZoneKind.Pair || pubZone.kind == MZZoneKind.Comparison) return pubZone.id;
            return MZIds.TeamProject;
        }

        // ------------------------------------------------------------------ rule 2: spoken need

        void RuleSpokenNeed(string speakerId, string line, string key)
        {
            if (string.IsNullOrEmpty(key)) return;
            foreach (var app in State.Apps)
            {
                if (app.owner == speakerId || !State.IsUser(app.owner)) continue;
                var f = app.Fact(key);
                if (f == null) continue;
                var z = State.ZoneOf(app.id);
                if (z == null || z.kind != MZZoneKind.Private || !State.MaySendCardsAbout(z)) continue;
                var pair = State.PairZoneOf(speakerId, app.owner);
                string target = pair != null ? pair.id : MZIds.TeamProject;
                // The speaker is never told who has it.
                var text = ComposeText(app.owner,
                    P(State.UserName(speakerId) + " said \"" + line + "\". Your "), Q(app, app.title), P(" has \""), Q(app, f.text),
                    P("\". The mediator does not tell anyone who has it."));
                Send(MZCardKind.Share, 2, app.owner, app.id, "", key, text, target, "", "");
            }
        }

        // ------------------------------------------------------------------ rule 3: plan drift

        void RulePlanDrift()
        {
            var planApp = State.App(MZIds.PlanWindow);
            foreach (var item in State.Plan.items)
            {
                if (!item.accepted || string.IsNullOrEmpty(item.requiredField)) continue;
                foreach (var app in State.Apps)
                {
                    if (app.kind != MZAppKind.Template || app.role != MZAppRole.Work || !State.IsUser(app.owner)) continue;
                    var z = State.ZoneOf(app.id);
                    if (z == null || z.kind != MZZoneKind.Private || !State.MaySendCardsAbout(z)) continue;
                    if (app.HasField(item.requiredField)) continue;
                    var text = ComposeText(app.owner,
                        P("The confirmed plan says \""), Q(planApp, item.text), P("\". Your "), Q(app, app.title),
                        P(" has no " + MZWording.FieldLabel(item.requiredField).ToLowerInvariant() + " field."));
                    Send(MZCardKind.PlanDrift, 3, app.owner, app.id, MZIds.PlanWindow, item.requiredField, text, "", item.id, "");
                }
            }
        }

        // ------------------------------------------------------------------ rule 4: follow-through

        /// <summary>Runs when every teammate has confirmed a decision. It checks private Work windows with the decision's fact.</summary>
        void RuleFollowThrough(MZDecision d)
        {
            if (d == null) return;
            var decisionsApp = State.App(MZIds.DecisionsWindow);
            foreach (var app in State.Apps)
            {
                if (app.role != MZAppRole.Work || !State.IsUser(app.owner)) continue;
                var g = app.Fact(d.topicKey);
                if (g == null || !MZTeamState.DecisionDisagrees(d, g)) continue;
                var z = State.ZoneOf(app.id);
                if (z == null || z.kind != MZZoneKind.Private || !State.MaySendCardsAbout(z)) continue;
                var text = ComposeText(app.owner,
                    P("The Decisions window says \""), Q(decisionsApp, d.text), P("\". Your "), Q(app, app.title), P(" says \""), Q(app, g.text), P("\"."));
                Send(MZCardKind.Conflict, 4, app.owner, app.id, MZIds.DecisionsWindow, d.topicKey, text, "", "", d.id);
            }
        }

        // ------------------------------------------------------------------ composing text (privacy rule)

        struct Piece
        {
            public string plain;
            public MZApp app;
            public string appText;
        }

        static Piece P(string s) => new Piece { plain = s };
        static Piece Q(MZApp app, string text) => new Piece { app = app, appText = text, plain = null };

        /// <summary>
        /// Builds card text. A piece taken from an app is allowed only when the recipient may quote it:
        /// their own app, an app public to them, or the Decisions window. Otherwise the text is null and no card is sent.
        /// </summary>
        string ComposeText(string recipient, params Piece[] pieces)
        {
            var sb = new StringBuilder();
            foreach (var p in pieces)
            {
                if (p.plain != null) { sb.Append(p.plain); continue; }
                if (!MayQuote(State, recipient, p.app)) return null;
                sb.Append(p.appText);
            }
            // A quote that already ends in punctuation needs no second period after the closing mark.
            return sb.ToString().Replace(".\".", ".\"").Replace("?\".", "?\"").Replace("!\".", "!\"");
        }

        /// <summary>The recipient's own app, an app public to the recipient, or the Decisions window.</summary>
        public static bool MayQuote(MZTeamState s, string recipient, MZApp app)
        {
            if (s == null || app == null) return false;
            if (app.id == MZIds.DecisionsWindow) return true;
            return app.owner == recipient || s.IsPublicTo(recipient, app);
        }

        /// <summary>
        /// Returns a string from another person's private app that the card text contains, or null when the card is clean.
        /// Allowed text: apps the recipient may quote, spoken lines, the plan and Decisions windows, zone titles the
        /// recipient can see, and user names.
        /// </summary>
        public static string FindPrivacyLeak(MZTeamState s, MZCard card)
        {
            if (s == null || card == null || string.IsNullOrEmpty(card.text)) return null;
            var allowed = new List<string>();
            foreach (var a in s.Apps) if (MayQuote(s, card.recipient, a)) AddTexts(a, allowed);
            foreach (var t in s.Log.transcript) allowed.Add(t.text);
            foreach (var i in s.Plan.items) allowed.Add(i.text);
            foreach (var d in s.Plan.decisions)
            {
                allowed.Add(d.text);
                allowed.Add(d.source);
                foreach (var st in d.steps) allowed.Add(st.text);
            }
            foreach (var z in s.Zones) if (s.CanSee(card.recipient, z)) allowed.Add(z.title);
            foreach (var u in s.Users) allowed.Add(u.name);

            var forbidden = new List<string>();
            foreach (var a in s.Apps) if (!MayQuote(s, card.recipient, a)) AddTexts(a, forbidden);
            foreach (var t in forbidden)
            {
                if (string.IsNullOrEmpty(t) || t.Length < 8) continue;
                if (card.text.IndexOf(t, StringComparison.OrdinalIgnoreCase) < 0) continue;
                bool alsoAllowed = false;
                foreach (var a in allowed)
                    if (!string.IsNullOrEmpty(a) && a.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0) { alsoAllowed = true; break; }
                if (!alsoAllowed) return t;
            }
            return null;
        }

        static readonly Regex NumberPattern = new Regex(@"\d+(\.\d+)?");

        /// <summary>
        /// The simple demo's second privacy guard, for short strings. FindPrivacyLeak skips any string shorter than 8
        /// characters, so it cannot catch a private number such as "20". This returns the first number in the line or
        /// in one of its button labels that no window the listener may quote shows, or null when every number is
        /// allowed. A number is allowed when it is the value of a fact on a window the listener may quote, or when it
        /// appears in the title or short name of such a window.
        /// </summary>
        public static string FindNumberLeak(MZTeamState s, MZCard card)
        {
            if (s == null || card == null) return null;
            var allowed = new HashSet<string>();
            foreach (var a in s.Apps)
            {
                if (!MayQuote(s, card.recipient, a)) continue;
                foreach (var f in a.facts) allowed.Add(MZWording.Num(f.number));
                foreach (var t in new[] { a.title, a.shortName })
                    if (!string.IsNullOrEmpty(t))
                        foreach (Match m in NumberPattern.Matches(t)) allowed.Add(m.Value);
            }
            string hit = FirstNumberNotIn(card.text, allowed);
            if (hit != null) return hit;
            if (card.buttons != null)
                foreach (var b in card.buttons)
                {
                    hit = FirstNumberNotIn(b.label, allowed);
                    if (hit != null) return hit;
                }
            return null;
        }

        static string FirstNumberNotIn(string text, HashSet<string> allowed)
        {
            if (string.IsNullOrEmpty(text)) return null;
            foreach (Match m in NumberPattern.Matches(text)) if (!allowed.Contains(m.Value)) return m.Value;
            return null;
        }

        /// <summary>Both privacy checks of the simple demo: the long strings of FindPrivacyLeak and the numbers of FindNumberLeak.</summary>
        public static string FindSimpleLeak(MZTeamState s, MZCard card) => FindPrivacyLeak(s, card) ?? FindNumberLeak(s, card);

        /// <summary>The privacy check for this mediator's style. The full demo keeps FindPrivacyLeak alone.</summary>
        string FindLeak(MZCard card) => Simple ? FindSimpleLeak(State, card) : FindPrivacyLeak(State, card);

        static void AddTexts(MZApp a, List<string> into)
        {
            into.Add(a.title);
            into.Add(a.shortName);
            into.Add(a.valueLabel);
            into.Add(a.sourceNote);
            foreach (var l in a.lines) into.Add(l.text);
            foreach (var f in a.facts) into.Add(f.text);
        }

        // ------------------------------------------------------------------ sending

        MZCard Send(MZCardKind kind, int rule, string recipient, string anchorId, string otherId, string topicKey, string text,
            string targetZoneId, string planItemId, string decisionId, float firstOther = float.NaN)
        {
            if (string.IsNullOrEmpty(text)) return null;
            otherId = otherId ?? "";

            // One open card per window and topic.
            foreach (var c in State.Cards)
                if (c.recipient == recipient && c.anchorAppId == anchorId && c.topicKey == topicKey && c.state == MZCardState.Open) return null;

            // No duplicate for the same pair of apps, unless it was snoozed and a new public event arrived (this one).
            MZCard same = null;
            foreach (var c in State.Cards)
                if (c.recipient == recipient && c.anchorAppId == anchorId && c.otherAppId == otherId && c.topicKey == topicKey) { same = c; break; }
            if (same != null && same.state != MZCardState.Snoozed && same.state != MZCardState.Withdrawn) return null;

            var card = same ?? new MZCard();
            if (same == null)
            {
                card.kind = kind;
                card.rule = rule;
                card.recipient = recipient;
                card.anchorAppId = anchorId;
                card.otherAppId = otherId;
                card.topicKey = topicKey;
                card.buttons = MZCard.ButtonsFor(kind);
                card.planItemId = planItemId ?? "";
                card.decisionId = decisionId ?? "";
                card.firstOtherNumber = firstOther;
            }
            string oldText = card.text;
            var oldButtons = card.buttons;
            card.text = text;
            card.targetZoneId = targetZoneId ?? "";
            // The simple demo checks the button labels too ("Change to 10"), so they are set before the check.
            if (Simple) FitButtons(card);

            var leak = FindLeak(card);
            if (leak != null)
            {
                card.text = oldText;
                card.buttons = oldButtons;
                State.Log.Note(State.StoryTime, "Card held back by the privacy check", "privacy");
                Debug.LogError("[MZ] privacy check stopped a card to " + recipient + " because it quoted another person's private window: " + leak);
                return null;
            }

            card.state = MZCardState.Open;
            card.pickerOpen = false;
            // A new line, or one that comes back, has not been spoken yet, so the agent's orb glows.
            card.spoken = false;
            card.createdAt = State.StoryTime;
            if (same == null)
            {
                card.id = State.NextCardId();
                State.AddCard(card);
            }
            FitButtons(card);
            Focus(card);
            State.NotifyChanged();
            State.Log.Note(State.StoryTime, "Card " + card.id + " (" + kind + ", rule " + rule + ") sent to " + State.UserName(recipient) + " about " + MZWording.TopicLabel(topicKey), "card");
            CardSent?.Invoke(card);
            return card;
        }

        // ------------------------------------------------------------------ keeping open cards true

        /// <summary>
        /// Checks every open card again after a window was shared, unshared, moved, or changed, or a comparison zone
        /// opened, settled, or closed. The privacy rule must hold for as long as a card is on screen, not only when it
        /// is sent:
        /// - A Share card closes when its owner shared the window some other way.
        /// - A rule 1 card is written again from the windows as they are now. When the public window is no longer
        ///   public to the recipient, or the two windows no longer disagree, the mediator withdraws the card.
        /// - Every open card is checked with FindPrivacyLeak, and a card that fails is withdrawn.
        /// Button subtitles and "Compare with team" follow the new state.
        /// </summary>
        void RecheckOpenCards()
        {
            if (State == null) return;
            bool changed = false;
            foreach (var card in State.Cards)
            {
                if (card.state != MZCardState.Open) continue;
                var anchor = State.App(card.anchorAppId);
                if (anchor == null) { changed |= Withdraw(card, "its window is gone"); continue; }

                // In the simple demo a line of either kind closes as soon as its own window is shared, by any means.
                // There it is withdrawn, not done, so it can come back when the window is private again and the
                // shared window it quotes changes. "Share with everyone" still ends as done, because Press sets that
                // after the move.
                if ((card.kind == MZCardKind.Share || (Simple && card.rule == 1)) && State.IsPublic(anchor))
                {
                    card.state = Simple ? MZCardState.Withdrawn : MZCardState.Done;
                    card.pickerOpen = false;
                    State.Log.Note(State.StoryTime, "Card " + card.id + " closed because " + State.UserName(card.recipient) + " shared " + anchor.title, "closed");
                    changed = true;
                    continue;
                }

                // The buttons still show the template the line used before this change.
                bool wasChange = Simple && card.rule == 1 && HasChangeButton(card);
                if (card.rule == 1)
                {
                    string text = RewriteRuleFacts(card, anchor);
                    if (text == null) { changed |= Withdraw(card, "what it quoted is no longer public to the recipient, or the windows agree now"); continue; }
                    if (text != card.text) { card.text = text; changed = true; }
                }

                // The simple demo checks the button labels too, so they follow the new text before the check.
                bool fitted = Simple && FitButtons(card);
                string leak = FindLeak(card);
                if (leak != null)
                {
                    State.Log.Note(State.StoryTime, "Card " + card.id + " withdrawn by the privacy check", "privacy");
                    Debug.LogWarning("[MZ] privacy check withdrew card " + card.id + " to " + card.recipient + ": " + leak);
                    changed |= Withdraw(card, null);
                    continue;
                }
                changed |= fitted;
                changed |= FitButtons(card);
                // A line written again with the other template is new to its listener, so the orb glows again.
                if (Simple && card.rule == 1 && card.spoken && wasChange != HasChangeButton(card))
                {
                    card.spoken = false;
                    changed = true;
                }
            }
            foreach (var u in State.Users) changed |= EnsureOneExpanded(u.id);
            if (changed) State.NotifyChanged();
        }

        /// <summary>The rule 1 text for an open card, written from the windows as they are now, or null when the card no longer holds.</summary>
        string RewriteRuleFacts(MZCard card, MZApp anchor)
        {
            var pub = State.App(card.otherAppId);
            if (pub == null || !State.IsPublicTo(card.recipient, pub) || pub.owner == card.recipient) return null;
            var f = pub.Fact(card.topicKey);
            var g = anchor.Fact(card.topicKey);
            if (f == null || g == null || !Disagree(f, g)) return null;
            if (Simple) return SimpleLineText(card.recipient, card.kind, pub, f, anchor, g, card.firstOtherNumber);
            return RuleFactsText(card.recipient, pub, f, anchor, g);
        }

        /// <summary>True when the card's buttons are those of the "now ... still" template ("Change to 10").</summary>
        static bool HasChangeButton(MZCard card)
        {
            foreach (var b in card.buttons) if (b.Action == MZButtons.ChangeMine) return true;
            return false;
        }

        /// <summary>Takes a card back. It can open again, with fresh text, when a new public event calls for it.</summary>
        bool Withdraw(MZCard card, string why)
        {
            if (card.state != MZCardState.Open) return false;
            card.state = MZCardState.Withdrawn;
            card.pickerOpen = false;
            if (why != null) State.Log.Note(State.StoryTime, "Card " + card.id + " withdrawn because " + why, "withdrawn");
            return true;
        }

        /// <summary>
        /// Sets the card's buttons for the current state. "Compare with team" appears only when every teammate can see
        /// the window the card compares against: a comparison zone is public to everyone, so it must never reveal a
        /// disagreement with a window in a pair zone. "Share now" says where it will move the window. Returns true when the buttons changed.
        /// </summary>
        bool FitButtons(MZCard card)
        {
            var want = Simple && card.rule == 1 ? SimpleButtons(card) : MZCard.ButtonsFor(card.kind);
            if (card.kind == MZCardKind.Conflict && !CanCompare(card))
                want.RemoveAll(b => b.label == MZButtons.CompareWithTeam);
            if (card.kind == MZCardKind.Share && !(Simple && card.rule == 1))
            {
                var dest = ShareDestination(card);
                foreach (var b in want)
                    if (b.label == MZButtons.ShareNow) b.subtitle = dest != null ? "Moves it to " + State.ZoneLabel(dest) : "";
            }
            bool same = want.Count == card.buttons.Count;
            for (int i = 0; same && i < want.Count; i++)
                same = want[i].label == card.buttons[i].label && want[i].subtitle == card.buttons[i].subtitle && want[i].Action == card.buttons[i].Action;
            if (same) return false;
            card.buttons = want;
            return true;
        }

        /// <summary>
        /// The two buttons of a simple demo line: "Share with everyone" (or "Share with Carol" for a pair zone), which
        /// presses "Share now", or, after the shared value changed, "Change to 10", which presses "Change mine" with
        /// the shared window as the source. "Not now" is always the second button.
        /// </summary>
        List<MZCardButton> SimpleButtons(MZCard card)
        {
            var list = new List<MZCardButton>();
            var pub = State.App(card.otherAppId);
            var f = pub != null ? pub.Fact(card.topicKey) : null;
            if (f != null && UsesChangeTemplate(card.kind, card.firstOtherNumber, f.number))
                list.Add(new MZCardButton("Change to " + MZWording.Num(f.number), "", MZButtons.ChangeMine));
            else
                list.Add(new MZCardButton("Share with " + ShareAudienceWord(card), "", MZButtons.ShareNow));
            list.Add(new MZCardButton(MZButtons.NotNow));
            return list;
        }

        /// <summary>"everyone" when "Share now" moves the window into a team zone, or the teammate's name for a pair zone.</summary>
        string ShareAudienceWord(MZCard card)
        {
            var dest = ShareDestination(card);
            if (dest != null && dest.kind == MZZoneKind.Pair)
            {
                var others = new List<string>();
                foreach (var m in dest.members) if (m != card.recipient) others.Add(m);
                return State.JoinNames(others);
            }
            return "everyone";
        }

        /// <summary>True when "Compare with team" may open (or join) a comparison zone for the card: the window it compares against is visible to everyone.</summary>
        bool CanCompare(MZCard card)
        {
            var other = State.App(card.otherAppId);
            return other == null || State.IsVisibleToAll(other);
        }

        /// <summary>Where "Share now" moves the window: the open comparison zone for the topic when it has a free cell, or else the zone the card names.</summary>
        public MZZone ShareDestination(MZCard card)
        {
            if (State == null || card == null) return null;
            var cmp = State.ComparisonFor(card.topicKey);
            if (cmp != null && cmp.FirstEmptyCell() >= 0) return cmp;
            var target = State.Zone(card.targetZoneId);
            return target != null && target.kind != MZZoneKind.Comparison ? target : State.Zone(MZIds.TeamProject);
        }

        /// <summary>
        /// Why a card button would do nothing, as a short message for the viewer, or null. Used after a press that
        /// returned false, so the person learns why (for example, one comparison zone is already open).
        /// </summary>
        public string WhyNot(string cardId, string button)
        {
            var card = State != null ? State.Card(cardId) : null;
            if (card == null) return null;
            if (button == MZButtons.CompareWithTeam)
            {
                var blocking = State.ComparisonBlocking(card.topicKey);
                if (blocking != null) return "Close " + State.ZoneLabel(blocking) + " first. One comparison zone can be open at a time.";
                if (!CanCompare(card)) return "The window this card is about is not visible to the whole team.";
            }
            if (button == MZButtons.ShareNow)
            {
                var dest = ShareDestination(card);
                if (dest != null && dest.FirstEmptyCell() < 0) return State.ZoneLabel(dest) + " is full.";
            }
            return null;
        }

        // ------------------------------------------------------------------ which card shows in full

        /// <summary>
        /// Shows one card in full and folds the recipient's other open cards into small tabs, so cards never cover the
        /// evidence of another card. Views call it when the recipient taps a tab. Returns true when something changed.
        /// </summary>
        public bool FocusCard(string cardId, string actorId)
        {
            var card = State != null ? State.Card(cardId) : null;
            if (card == null || card.recipient != actorId || card.state != MZCardState.Open) return false;
            if (!Focus(card)) return false;
            State.NotifyChanged();
            return true;
        }

        bool Focus(MZCard card)
        {
            bool changed = card.collapsed;
            card.collapsed = false;
            foreach (var c in State.Cards)
            {
                if (c == card || c.recipient != card.recipient || c.state != MZCardState.Open || c.collapsed) continue;
                c.collapsed = true;
                changed = true;
            }
            return changed;
        }

        /// <summary>When a recipient's full card closed, the newest open card left opens in full.</summary>
        bool EnsureOneExpanded(string recipient)
        {
            MZCard newest = null;
            foreach (var c in State.Cards)
            {
                if (c.recipient != recipient || c.state != MZCardState.Open) continue;
                if (!c.collapsed) return false;
                newest = c;
            }
            if (newest == null) return false;
            newest.collapsed = false;
            return true;
        }

        // ------------------------------------------------------------------ card buttons

        /// <summary>
        /// Handles a card button. Only the recipient can press, and only on an open card.
        /// For "Change mine" on a Conflict card, call once with no source to open the picker, then again with the
        /// chosen option's appId (see <see cref="SourceOptions(string)"/>). Returns true when something happened.
        /// </summary>
        public bool Press(string cardId, string button, string actorId, string sourceAppId = null)
        {
            if (State == null) return false;
            var card = State.Card(cardId);
            if (card == null || card.recipient != actorId || card.state != MZCardState.Open) return false;
            var anchor = State.App(card.anchorAppId);
            bool ok = false;
            using (State.Batch())
            {
                switch (button)
                {
                    case MZButtons.CompareWithTeam:
                        if (card.kind == MZCardKind.Conflict && anchor != null && CanCompare(card))
                        {
                            var zone = State.OpenComparison(card.topicKey, actorId, anchor, State.App(card.otherAppId));
                            if (zone != null) { card.state = MZCardState.Done; ok = true; }
                        }
                        break;

                    case MZButtons.AddTheField:
                    case MZButtons.ChangeMine:
                        if (card.kind == MZCardKind.PlanDrift)
                        {
                            ok = State.AddField(card.anchorAppId, card.topicKey, actorId);
                            if (ok) card.state = MZCardState.Done;
                        }
                        else if (card.kind == MZCardKind.Conflict && anchor != null)
                        {
                            if (string.IsNullOrEmpty(sourceAppId)) { card.pickerOpen = true; ok = true; break; }
                            MZSourceOption pick = null;
                            foreach (var o in SourceOptions(card)) if (o.appId == sourceAppId) { pick = o; break; }
                            if (pick == null) break;
                            ok = State.SetFact(anchor.id, card.topicKey, pick.number, MZWording.Phrase(anchor, card.topicKey, pick.number, pick.text), actorId);
                            if (ok) { card.state = MZCardState.Done; card.pickerOpen = false; }
                        }
                        break;

                    case MZButtons.Cancel:
                        card.pickerOpen = false;
                        ok = true;
                        break;

                    case MZButtons.NotNow:
                        card.state = MZCardState.Snoozed;
                        card.pickerOpen = false;
                        ok = true;
                        break;

                    case MZButtons.NotAConflict:
                        if (card.kind != MZCardKind.Conflict) break;
                        card.state = MZCardState.Dismissed;
                        State.Log.Note(State.StoryTime, "False alarm: " + State.UserName(actorId) + " said card " + card.id + " about " + MZWording.TopicLabel(card.topicKey) + " is not a conflict", "false-alarm");
                        ok = true;
                        break;

                    case MZButtons.ShareNow:
                        // In the simple demo a Conflict line can also share its window ("Share with everyone").
                        if ((card.kind != MZCardKind.Share && !(Simple && card.rule == 1)) || anchor == null) break;
                        {
                            var dest = ShareDestination(card);
                            MoveResult r = dest != null ? State.TryMove(actorId, anchor.id, dest.id, -1) : MoveResult.NoSuchZone;
                            if (r != MoveResult.Ok && dest != null && dest.kind == MZZoneKind.Comparison)
                            {
                                var target = State.Zone(card.targetZoneId);
                                r = State.TryMove(actorId, anchor.id, target != null && target.kind != MZZoneKind.Comparison ? target.id : MZIds.TeamProject, -1);
                            }
                            // The window may already be public (the recheck closes such a card, but be safe): the card is done.
                            if (r == MoveResult.NoChange && State.IsPublic(anchor)) r = MoveResult.Ok;
                            if (r == MoveResult.Ok) { card.state = MZCardState.Done; ok = true; }
                        }
                        break;

                    case MZButtons.Never:
                        card.state = MZCardState.Dismissed;
                        ok = true;
                        break;

                    case MZButtons.PlanIsWrong:
                        if (card.kind != MZCardKind.PlanDrift) break;
                        {
                            var item = State.Plan.Item(card.planItemId);
                            string what = item != null ? item.text : MZWording.FieldLabel(card.topicKey);
                            State.AddPlanItem("Check this plan line: " + what, State.UserName(actorId), false, actorId);
                            card.state = MZCardState.Done;
                            ok = true;
                        }
                        break;
                }
                if (ok)
                {
                    State.Log.Note(State.StoryTime, State.UserName(actorId) + " pressed \"" + button + "\" on card " + card.id, "answer");
                    EnsureOneExpanded(actorId);
                    State.NotifyChanged();
                }
            }
            return ok;
        }

        // ------------------------------------------------------------------ the simple demo: speaking and bringing a line back

        /// <summary>
        /// The recipient's bubble showed the line, so the card is spoken and the orb stops glowing. Only the recipient
        /// can hear their own line, and only while it is open. Returns true when the line is spoken now.
        /// </summary>
        public bool Speak(string cardId, string actorId)
        {
            var card = State != null ? State.Card(cardId) : null;
            if (card == null || card.recipient != actorId || card.state != MZCardState.Open) return false;
            if (card.spoken) return true;
            card.spoken = true;
            State.Log.Note(State.StoryTime, "The agent spoke card " + card.id + " to " + State.UserName(actorId), "spoken");
            State.NotifyChanged();
            return true;
        }

        /// <summary>
        /// True when Reopen would bring the line back: it is the listener's own rule 1 line, put away with "Not now",
        /// its window is still private, and the shared window it quotes is still public to the listener and still
        /// disagrees. The demo bar uses this to tell whether a step can still run.
        /// </summary>
        public static bool CanReopen(MZTeamState s, MZCard card, string actorId)
        {
            if (s == null || card == null || card.recipient != actorId || card.state != MZCardState.Snoozed || card.rule != 1) return false;
            var anchor = s.App(card.anchorAppId);
            if (anchor == null || s.IsPublic(anchor)) return false;
            var pub = s.App(card.otherAppId);
            if (pub == null || pub.owner == card.recipient || !s.IsPublicTo(card.recipient, pub)) return false;
            return Disagree(pub.Fact(card.topicKey), anchor.Fact(card.topicKey));
        }

        /// <summary>
        /// Brings back a line that its recipient put away with "Not now", when it still holds: its window is still
        /// private, the shared window is still public to the recipient and still disagrees, and the line passes the
        /// privacy check. The line is written again from the windows as they are now and is not spoken yet.
        /// </summary>
        public bool Reopen(string cardId, string actorId)
        {
            var card = State != null ? State.Card(cardId) : null;
            if (!CanReopen(State, card, actorId)) return false;
            var anchor = State.App(card.anchorAppId);
            string text = RewriteRuleFacts(card, anchor);
            if (text == null) return false;
            string oldText = card.text;
            var oldButtons = card.buttons;
            card.text = text;
            card.buttons = new List<MZCardButton>(card.buttons);
            FitButtons(card);
            if (FindLeak(card) != null)
            {
                card.text = oldText;
                card.buttons = oldButtons;
                return false;
            }
            using (State.Batch())
            {
                card.state = MZCardState.Open;
                card.pickerOpen = false;
                card.spoken = false;
                FitButtons(card);
                Focus(card);
                State.Log.Note(State.StoryTime, State.UserName(actorId) + " brought back card " + card.id, "reopen");
                State.NotifyChanged();
            }
            CardSent?.Invoke(card);
            return true;
        }

        public List<MZSourceOption> SourceOptions(string cardId) => SourceOptions(State != null ? State.Card(cardId) : null);

        /// <summary>
        /// Sources the recipient can see for "Change mine": the Decisions window when it has a decision on the topic,
        /// Source windows public to the recipient or owned by them, and the public window the card compares against.
        /// </summary>
        public List<MZSourceOption> SourceOptions(MZCard card)
        {
            var list = new List<MZSourceOption>();
            if (card == null || State == null) return list;
            var d = State.Plan.DecisionFor(card.topicKey);
            if (d != null)
                list.Add(new MZSourceOption { appId = MZIds.DecisionsWindow, label = "Decisions window: " + d.text, number = d.value, text = d.text });
            foreach (var app in State.Apps)
            {
                if (app.id == card.anchorAppId) continue;
                var f = app.Fact(card.topicKey);
                if (f == null) continue;
                if (!(app.owner == card.recipient || State.IsPublicTo(card.recipient, app))) continue;
                if (app.role != MZAppRole.Source && app.id != card.otherAppId) continue;
                list.Add(new MZSourceOption { appId = app.id, label = app.title + " (" + State.UserName(app.owner) + "): " + f.text, number = f.number, text = f.text });
            }
            return list;
        }

        // ------------------------------------------------------------------ comparison zone controls

        /// <summary>
        /// The control labels a comparison zone shows: "Settle with this source" when the zone holds a source (or
        /// "Settle without a source"), "Ask the mediator for options" for Limit topics only, "We'll handle it" until the
        /// zone is settled or handled, and "Close".
        /// </summary>
        public List<string> ZoneButtons(string zoneId)
        {
            var list = new List<string>();
            var z = State != null ? State.Zone(zoneId) : null;
            if (z == null || z.kind != MZZoneKind.Comparison) return list;
            if (!z.settled) list.Add(State.SettleSource(z) != null ? MZButtons.Settled : MZButtons.SettleWithoutSource);
            if (State.IsLimitTopic(z)) list.Add(MZButtons.AskForOptions);
            if (!z.handledByTeam && !z.settled) list.Add(MZButtons.WellHandleIt);
            list.Add(MZButtons.Close);
            return list;
        }

        /// <summary>Handles "Settle with this source" (or "Settle without a source"), "Ask the mediator for options", "We'll handle it", and "Close".</summary>
        public bool PressZone(string zoneId, string button, string actorId)
        {
            if (State == null) return false;
            var z = State.Zone(zoneId);
            if (z == null || z.kind != MZZoneKind.Comparison || !State.IsUser(actorId) || !State.CanSee(actorId, z)) return false;
            switch (button)
            {
                case MZButtons.Settled:
                case MZButtons.SettleWithoutSource: return State.SettleComparison(zoneId, actorId) != null;
                case MZButtons.AskForOptions: return AskForOptions(zoneId, actorId);
                case MZButtons.WellHandleIt: return State.HandleComparison(zoneId, actorId);
                case MZButtons.Close: return State.CloseComparison(zoneId, actorId);
            }
            return false;
        }

        /// <summary>Lists options for a Limit topic in the comparison zone. The mediator lists them and does not pick one.</summary>
        public bool AskForOptions(string zoneId, string actorId)
        {
            var z = State != null ? State.Zone(zoneId) : null;
            if (z == null || !State.IsLimitTopic(z)) return false;
            return State.SetComparisonOptions(zoneId, MZWording.OptionsFor(z.topicKey), actorId);
        }

        // ------------------------------------------------------------------ plan window controls

        /// <summary>
        /// Handles the plan window buttons: "Confirm plan" (itemId ignored), "Accept" on a gray line, "Mine" on an
        /// accepted line with no owner, and "Start" and "Done" on a line the actor claimed.
        /// </summary>
        public bool PressPlan(string itemId, string button, string actorId)
        {
            if (State == null || !State.IsUser(actorId)) return false;
            var item = State.Plan.Item(itemId);
            switch (button)
            {
                case MZButtons.ConfirmPlan: return State.ConfirmPlan(actorId);
                case MZButtons.Accept: return item != null && State.AcceptPlanItem(itemId, actorId);
                case MZButtons.Mine: return item != null && item.accepted && State.Plan.planConfirmed && State.ClaimPlanItem(itemId, actorId);
                case MZButtons.Start: return item != null && item.owner == actorId && item.status == MZStepStatus.ToDo && State.SetPlanItemStatus(itemId, MZStepStatus.Doing, actorId);
                case MZButtons.Done: return item != null && item.owner == actorId && item.status != MZStepStatus.Done && State.SetPlanItemStatus(itemId, MZStepStatus.Done, actorId);
            }
            return false;
        }

        // ------------------------------------------------------------------ Decisions window controls

        /// <summary>Handles "Confirm" (stepIndex ignored), "Mine", and "Done" in the Decisions window.</summary>
        public bool PressDecision(string decisionId, string button, string actorId, int stepIndex = -1)
        {
            if (State == null) return false;
            switch (button)
            {
                case MZButtons.Confirm: return State.ConfirmDecision(decisionId, actorId);
                case MZButtons.Mine: return State.ClaimStep(decisionId, stepIndex, actorId);
                case MZButtons.Done: return State.CompleteStep(decisionId, stepIndex, actorId);
            }
            return false;
        }
    }
}
