# Game design & rules

This document describes the current rules and design of Hakwadag Assassin Game. It is the authoritative reference for how the game is meant to behave. When a change alters the rules, update this document in the same change.

Implementation pointers live in AGENTS.md; this file is about behavior, not code.

## Overview

An online real-world tagging game. Players are assigned targets from within their group and must complete a tag under the specific conditions described by the assignment. Mobile-first PWA with push notifications. Game state is temporary (Redis) — games are lightweight and disposable.

## Lifecycle & roles

- Games are created by a **Creator** (role 1); they can promote **Co-admins** (role 2). Admins manage conditions, safe times, moderators and settings.
- Lifecycle: `NotStarted → Active → Ended`. Assignments and tags only exist while Active.
- Players join with an invite code. A player can leave and rejoin; assignments whose target leaves are invalidated (`TargetLeft`).

## Game cleanup & homepage

- A **creator** can delete a game that has **not started** (`NotStarted`). Deletion removes the game plus all child data (memberships, assignments, tag submissions, invite-code index). Once a game has started it cannot be deleted — only ended.
- **Finished games** (`Ended`) can be **hidden** per player (a self-service `IsHidden` membership flag). Hiding a not-started or active game is rejected. Hidden games leave the main list but stay visible in the collapsed **Archived** section, where they can be unhidden.
- **Auto-archive**: a finished game older than 7 days (computed client-side from `EndedAt`) moves to the **Archived** section automatically. No backend timer; the hide flag persists server-side.

## Assignments

- At game start every participating player receives one assignment via a **derangement** of the player list (each player hunts a different player; nobody hunts themselves).
- A player has at most one active assignment. After completing (or abandoning) an assignment, the next one is created by the background service once the **assignment cooldown** expires (`assignmentCooldownMinutes`, 0 disables).
- An assignment carries exactly **2 random conditions** drawn from the game's condition library. The hunter fulfills **one** of them when submitting a tag.
- A player may **reroll** the conditions: re-rolls the condition set for the same target, consumes one of `maxRerollsPerPlayer` (default 2, per-game). Rerolling does not change the target, the cooldown timer, or revenge status. The new set is drawn **excluding the assignment's current conditions** (matched by type and parameters, e.g. the same "with X people" threshold or the same specific person); if that leaves fewer than 2 candidates, the draw falls back to the full library, preferring templates that don't repeat the current conditions. Only when the library has fewer than 2 distinct templates can the same condition appear twice on one assignment. Replacement assignments after a completed/abandoned one always draw from the full library.
- A player may **abandon** an assignment: gives it up entirely (`Abandoned` status). The next assignment is gated by the cooldown anchored at the abandon moment. Abandoning preserves outstanding grudges (see below) and awards nothing.
- Assignment statuses: `Active, Completed, Voided (admin), TargetLeft, Abandoned`.

## Conditions

- `Alone` — target must be alone.
- `WithSpecificPerson` — target must be with a particular player (shown by display name).
- `WithXPeople` — target must be with at least N people.
- `MundaneAction` — target must be doing a mundane action (fixed list: eating, drinking, sitting, talking, walking, laughing).
- `Custom` — admin-authored free text; never translated.
- Built-in conditions are described bilingually (English/Dutch) by `ConditionDescriptions` (application layer); Core stays language-neutral.

## Tag flow

1. Hunter submits a tag choosing one condition of the assignment.
2. The tag is **pending** until the target confirms or denies it, or the **confirmation timeout** (per-game, default 5 minutes) elapses → auto-confirm.
3. One pending tag at a time per hunter (no second submission while a tag is pending).
4. Safe-time blocks (admin-defined daily recurring windows) forbid tagging; the UI blocks submission and the backend validates.
5. Admins can void tags; voiding reverses the awarded points (base + condition; not bonuses).

## Scoring

- Base points per confirmed tag: `basePointsPerTag` (default 100), plus per-condition bonuses (`conditionBonuses` dictionary, e.g. Alone +15).
- Bonuses (see comeback/revenge below) stack; the theoretical maximum per tag is 200 (base + revenge bonus + comeback bonus).

## Catch-up & grudges

**"Behind" rule** (transparent, deterministic): a player is *behind* when they are not the leader AND (leader score − player score) ≥ `comebackThresholdTags × basePointsPerTag`. Defaults: threshold 3 → 300+ points behind. All catch-up is visible in the rules, never hidden handicaps.

**Comeback bonus** (passive): +`comebackBonusPoints` (default 50) on any completed tag when, at completion: the player is behind AND has not completed a tag in the last `comebackWindowHours` (default 12) AND the game is at least that old. Stacks with the revenge bonus. Self-limiting: switches off once out of the behind state.

**Grudges** (active, opt-in): a grudge is a player who confirmed-tagged you **since your last completed assignment**. When such a grudge is fresh and your assignment would be replaced, the game instead asks: *"Do you want revenge?"* — claim (revenge assignment targeting the tagger) or skip (normal assignment). Unanswered offers auto-claim normal after `grudgeOfferExpiryHours` (default 24). Claiming or skipping sends no push (you acted in the app).

- **Outstanding grudges**: players who tagged you and have not been repaid (your most recent tag on them is older than their most recent tag on you). With 1 candidate the offer shows a simple question; with 2+ a choice list ("Who's paying for it?").
- **Revenge bonus**: +`revengeBonusPoints` (default 50) when completing a revenge assignment while behind. Stacks with comeback (max 200/tag).
- **Switch to revenge**: a behind player without a fresh grudge (or with an active assignment) may one-time switch their current assignment's target to an outstanding tagger (conditions regenerate). One-way. Same +50-while-behind payout and badges.
- **Anti-chain**: revenge never twice in a row — after completing a revenge assignment the next one is always normal.
- **Revenge/comeback copy never mentions the player's standing** ("You're behind…" is demeaning); the UI presents the offer and bonus neutrally.

## Badges

Rule-based, deterministic; shown on the leaderboard (icon + label + semantic color: FirstBlood red, revenge family primary, FinalHour amber, HatTrick green) and told through feed stories. Badges never push.

- **First Blood** — the first confirmed tag of the game (unique).
- **Revenge / Feud / Vendetta** — completing a tag on a player who tagged you before (any path, ring or revenge). Chain level counts **completed mutual exchanges** (min of each side's prior tag-backs): 0 → Revenge, 1 → Feud, ≥2 → Vendetta. One-sided pressure never escalates the victim's badge. Repeatable across different people; the leaderboard shows a ×N counter.
- **Final Hour** — a confirmed tag in the last `finalStretchHours` (default 2) of a scheduled game end; once per player per game. Never awarded in games without a scheduled end.
- **Hat-trick** — the 3rd confirmed tag within a rolling 24h window (only the exact 3rd earns it); repeatable, counted.

## Activity feed

- Every resolved tag, lead change and badge generates a finished one-line story (slot-filled templates, generated once at event time in **English and Dutch**; entries persist both texts).
- Confirmed tags are public (both players named). Denied attempts are vague ("Someone tried to tag X — and failed"). Pending tags never appear.
- Storage: capped Redis list per game (1000 entries), cursor pagination (`before`), live updates via SignalR `feedUpdated`. Lead changes are detected on score updates.
- Old entries predating the bilingual system stay English-only (no backfill).
- Custom condition text is never translated; it is admin-authored content.

## Push notifications

- Personal only: events involving the player (tagged, grudge offer, behind-episode revenge availability, assignment created). No pushes for badges or for actions the player performed in the app (claiming revenge, switching, abandoning).
- Templates are localized client-side (service worker + `push.*` i18n keys); condition parameters are sent bilingually.

## Settings

Per-game settings, editable by admins on the game admin page **only before the game starts** (and at creation):

| Setting | Default | Meaning |
|---|---|---|
| maxPlayers | 20 | Player cap (cannot drop below current count) |
| basePointsPerTag | 100 | Base points per confirmed tag |
| confirmationTimeout | 5 min | Auto-confirm time for pending tags |
| assignmentCooldownMinutes | 30 | Cooldown between assignments (also anchors after abandon) |
| maxRerollsPerPlayer | 2 | Condition rerolls per player per game |
| comebackThresholdTags | 3 | Behind threshold in full tags |
| comebackBonusPoints | 50 | Passive catch-up bonus |
| comebackWindowHours | 12 | Quiet window + minimum game age for passive mechanics |
| revengeBonusPoints | 50 | Bonus for completing a revenge while behind |
| grudgeOfferExpiryHours | 24 | Revenge offer lifetime before auto-claim normal |
| finalStretchHours | 2 | Final Hour badge window |

Confirmation timeout and assignment cooldown remain editable while the game is active (existing admin endpoints); everything else locks at start.

## Dev tools

The dev panel (player switcher) can: seed games/feed entries, set any player's score, forge backdated tags (real resolution path — bonuses/badges/grudges evaluate on the forged timestamps), set game end or start times, force assignments, and expire bounties (once they exist). Every testable state is reachable in seconds; backend tests with `-c Release` while the dev backend runs (see AGENTS.md).

## Planned: bounty event

An admin-started, short-lived bounty targeting one (usually leading) player: everyone gets it simultaneously, public to the target, first-past-the-post claiming, unclaimed expiry pays the target a survival bonus. Design details live in the OpenChamber project knowledge panel ("Bounty event feature" plan). Not yet implemented.
