# *Deadweight* — Game Design Document (GDD)

---

## 1. Game Information

| Field | Details |
| :--- | :--- |
| **Title** | *Deadweight* (Working Title) |
| **Genre** | 3D Third-Person Psychological Horror / Fishing & Survival Shooter |
| **Platform** | PC (Windows, Keyboard & Mouse) |
| **Engine** | Unity 6 (`6000.5.9f1`) |
| **Core Base Pack** | `3rdPerson+Fly` Controller + Mixamo Character Rig (`ERICA T-pose`) + `LowPolyWeapons_LITE` (`Weapon_02`) |
| **Target Audience** | Fans of atmospheric psychological horror, narrative twists, and slow-burn indie fishing horror |
| **Developers** | [Your Name / Team Name] |

---

## 2. Game Overview

### Story & Premise
You play as an isolated lakeside fisherman living in a quiet cabin. On the surface, your days begin calmly—you cast your line from the dock and reel in ordinary fish. Yet day by day, **Insanity** rooted in repressed **survivor's guilt** creeps into your mind:
1. **Early Days:** Peaceful fishing and normal catches (`Silver Lake Trout`, `Freshwater Perch`, `River Catfish`).
2. **Escalating Guilt:** As days pass and Insanity rises (`>= 50%`), catches warp into severed body parts (`Severed Hand`, `Child's Torn Sleeve & Arm`, `Waterlogged Skull`), fog and darkness tighten around the lake, and shadow manifestations stalk the shoreline.
3. **Peak Insanity — The Struggle Catch:** At `100%` Insanity, your next cast hooks something massive. You struggle intensely to reel it in—pulling up a terrifying **Boss Manifestation** from the water.
4. **Boss Fight & Revelation Cutscene:** After defeating the boss with your rifle, a dialogue cutscene reveals the truth:
   * The boss is actually **his late wife**.
   * One night while he was away, **robbers broke into their house**. She fought back to protect their children, **but the robbers had no mercy and shot them all**.
   * Walking home that night, he sensed something was wrong from afar; drawing closer, he saw the front door standing open and was shattered by the sight of his dead family.
   * **The Twist:** He is **not a murderer**—only a grieving father and husband consumed by the guilt that he arrived too late to protect them.
   * **The Basement Truth:** What is locked in the cabin's basement is **not a body**, but a collection of all his family's belongings and keepsakes (photos, toys, her coat) he sealed away to preserve their memories.
5. **Epilogue:** After the cutscene, the boss fades away in peace and the fog lifts. Opening the **Basement Door** reveals their keepsakes and transitions to the final scene: **standing at their grave with flowers in hand, finally smiling at them**.

### Player Objectives
1. **Days 1–4:** Fish normally at the dock as guilt/insanity escalates day by day.
2. **Combat Survival:** Swap to your Rifle (`[2]`) to defend yourself from shadow enemies as insanity grows.
3. **Peak Insanity Boss:** Reel in the massive struggle catch at `100%` Insanity and defeat the Boss.
4. **Closure:** Complete the revelation cutscene, open the unlocked **Basement Door** to face the family keepsakes, and reach the grave epilogue.

### Win & Lose Conditions
* **Win / True Ending (`AT PEACE — FLOWERS AT THEIR GRAVE`):** Reach `100%` Insanity, reel in and defeat the Boss, finish the revelation cutscene, and open the unlocked `BasementDoor`.
* **Lose Condition (`YOU DID NOT SURVIVE`):** Player Health (`PlayerHealth`) drops to `0` during shoreline enemy attacks or the boss fight.

---

## 3. Gameplay Mechanics

### Movement & Camera (`BasicBehaviour`, `MoveBehaviour`, `ThirdPersonOrbitCamBasic`, `AimBehaviourBasic`)
* **Third-Person Locomotion:** `WASD` movement, `Shift` sprint (disabled while aiming), `Space` jump, orbit camera with collision prevention.
* **Left-Shoulder Over-the-Shoulder ADS (`AimBehaviourBasic.cs`):**
  * Holding **Right Mouse Button** (gated to `ItemType.Rifle`) shifts the camera to the left shoulder (`aimPivotOffset.x = -0.5f`, `aimCamOffset.x = -0.4f`, `aimCamOffset.z = -1.4f`), draws the center crosshair, and tilts `mixamorig:Spine1` (`invertPitch = true`) vertically with camera pitch.

### 4-Slot Hotbar (`HotbarManager.cs`, `ItemData.cs`, `PlayerInteraction.cs`)
* `Slot_0` (`[1]`): **Fishing Rod** (`ItemType.FishingRod`)
* `Slot_1` (`[2]`): **Rifle** (`ItemType.Rifle` — `Weapon_02` under `mixamorig:RightHand/WeaponSocket`)
* `Slot_2`–`Slot_3` (`[3]`, `[4]`): Expandable pickup slots (`[E]` to pick up, `[Q]` to drop).

### Fishing & Boss Struggle (`FishingZone.cs`)
* **Normal Fishing (`0–99%` Insanity):** Cast at the dock (`[E]` / `LMB`), wait for bite splash, hook, and tap `3` times to reel in.
* **Boss Struggle Catch (`100%` Insanity):** Casting hooks a massive entity (`bossReelTapsRequired = 10`, with `bossStruggleDecayRate = 0.85/sec` pushing back if the player pauses). Completing the reel spawns `BossEnemy` from the lake.

### Shooting, Enemies & Boss (`RifleShooter.cs`, `ShadowEnemy.cs`, `BossEnemy.cs`, `IDamageable.cs`)
* **Rifle Combat:** Center-screen raycast (`35` base damage, `2x` headshot multiplier, `12`-round mag with `[R]` reload, hitmarkers, bullet tracers).
* **Shadow Stalkers (`ShadowEnemy`):** Ground-snapping enemies spawned by `EnemySpawner` as insanity climbs (`25%+`).
* **Wife Manifestation (`BossEnemy`):** `350` HP boss with HUD health bar, Phase 1 stalking/melee, and Phase 2 (`< 60%` HP) speed boost + burst lunges. Upon defeat, combat halts and `CutsceneDialogueManager` begins.

### Insanity & Day Progression (`InsanityManager.cs`)
* Tracks `currentDay` and `insanity` (`0–100`, `+25` per catch).
* Smoothly darkens ambient/directional lighting, thickens `RenderSettings.fogDensity`, scales heartbeat/whispers audio, and flips catches from fish to body parts at `>= 50` Insanity.
* After the post-boss cutscene (`CompleteTruthCutscene`), restores warm dawn lighting, clears fog, sets insanity to `0`, and unlocks `BasementDoor`.

---

## 4. Game Flow

```
[Main Menu (Live 3D Lake Overlook)]
   ├──► [Settings & Controls] (Volume, Sensitivity, Fullscreen, Keybinds)
   └──► [Cabin Prep Lobby (3D Character & Weapon Showcase)]
           • Preview Slot 1 (Fishing Rod) / Slot 2 (Hunting Rifle)
           • Choose Supply Perk (Reinforced Tackle / Hollow-Point Shells / Heavy Raincoat)
           • Choose Difficulty (Story / Standard / Nightmare)
           • Ready Up ──► [START DAY 1]
                                │
                                ▼
[Day 1 Outside Cabin] ──► [Dock Fishing] ──► [Normal Fish -> Body-Part Hallucinations]
                                │                                  │
                                │       ◄── [Defend with Rifle] ◄──┘
                                ▼
                     [Peak Insanity (100%)]
                                │
                                ▼
              [Dock Boss Struggle Reel] ──► [Boss Fight: The Drowning Echo]
                                                        │
                                              (Boss HP == 0)
                                                        ▼
                                      [Revelation Dialogue Cutscene]
                                 (Robbery truth, not a murderer, keepsakes)
                                                        │
                                                        ▼
                                [Boss Disappears + Dawn Light + Basement Unlocks]
                                                        │
                                                        ▼
                                 [Open Basement Door -> Family Keepsakes]
                                                        │
                                                        ▼
                             [Epilogue: At Their Grave with Flowers, Smiling]
```

---

## 5. Level Design

### Environment Zones (`Assets/just.unity`)
1. **The Cabin & Basement Door (`BasementDoor`):** Familiar home whose locked basement symbolizes sealed grief until the boss cutscene reveals what's inside.
2. **The Wooden Dock (`FishingZone`):** Primary loop hub—peaceful on Day 1, claustrophobic in crimson fog by Day 4, and the stage for the Boss Struggle Reel.
3. **The Foggy Shoreline (`EnemySpawner`):** Surroundings where `ShadowEnemy` manifestations emerge from the mist during higher-insanity days.
4. **The Graveyard Epilogue (`Grave_Epilogue_Placeholder`):** Bright, peaceful clearing with a family headstone and flowers where the ending concludes.

### Day-by-Day Pacing
| Day | Insanity After Catch | Catch Type | Enemy Threat | Atmosphere |
| :--- | :--- | :--- | :--- | :--- |
| **Day 1** | `25%` | Normal Fish | `1` Shadow Stalker spawns after catch | Light evening mist |
| **Day 2** | `50%` | Body Part Hallucination | Up to `2` Stalkers | Fog thickens, whispers begin |
| **Day 3** | `75%` | Body Part Hallucination | Up to `4` Stalkers | Heavy darkness, red vignette |
| **Day 4** | `100%` | Peak Guilt Reached | Boss Struggle Hook ready at Dock | Peak fog -> Boss Fight -> Dawn |

---

## 6. Storyboard Panels

| Panel | Visual / Sketch Placeholder | Player Action | Camera / Animation / UI | Scene Cue |
| :--- | :--- | :--- | :--- | :--- |
| **1. Day 1 — Quiet Waters** | `[Sketch/Screenshot: Player casting off wooden dock]` | Equip `[1]` Rod, cast & reel normal fish | Wide orbit cam; bobber & fishing line | `"DAY 1 — Caught: Silver Lake Trout"` |
| **2. Rising Guilt** | `[Sketch/Screenshot: Pulling up severed hand w/ ring in fog]` | Reel catch at `>= 50%` Insanity | Crimson vignette intensifies; fog closes in | `"HALLUCINATION: Severed Hand"` |
| **3. Fighting the Shadows** | `[Sketch/Screenshot: Left-shoulder rifle aim in fog]` | Swap `[2]`, hold `RMB` + shoot `LMB` | `AimBehaviourBasic` ADS (`RifleAimIdle` 30–31f) | Tracer hit + enemy dissolves |
| **4. The Struggle Hook** | `[Sketch/Screenshot: Violent water splash & mash prompt]` | Cast at `100%` Insanity; mash `[E]`/`LMB` | Bobber thrashes; struggle bar resists | **Boss emerges** + Boss HP bar |
| **5. Truth Cutscene** | `[Sketch/Screenshot: Dialogue panel over calmed silhouette]` | Advance dialogue (`[Space]`/`[E]`/Click) | Boss tint calms; 9-line story revelation | Boss vanishes; warm dawn returns |
| **6. Keepsakes & Grave** | `[Sketch/Screenshot: Open basement keepsakes -> Grave w/ flowers]` | Open unlocked `BasementDoor` (`[E]`) | Door opens onto keepsakes -> Grave cam | Ending: *"Flowers at Their Grave"* |

---

## 7. Unity Implementation

### Scenes & Scripts
* **Scene:** [`Assets/just.unity`](file:///c:/Users/Angel/Unity%20user%20templates/TEST%20GROUND/Assets/just.unity)
* **Core Controller & Hotbar:** [`AimBehaviourBasic.cs`](file:///c:/Users/Angel/Unity%20user%20templates/TEST%20GROUND/Assets/3rdPerson+Fly/Scripts/PlayerScripts/AimBehaviourBasic.cs), [`HotbarManager.cs`](file:///c:/Users/Angel/Unity%20user%20templates/TEST%20GROUND/Assets/interaction/HotbarManager.cs), [`ItemData.cs`](file:///c:/Users/Angel/Unity%20user%20templates/TEST%20GROUND/Assets/interaction/ItemData.cs)
* **Gameplay & Narrative Systems (`Assets/Deadweight/Scripts/`):**
  * [`FishingZone.cs`](file:///c:/Users/Angel/Unity%20user%20templates/TEST%20GROUND/Assets/Deadweight/Scripts/FishingZone.cs) — normal fishing + Peak Insanity boss struggle reel
  * [`InsanityManager.cs`](file:///c:/Users/Angel/Unity%20user%20templates/TEST%20GROUND/Assets/Deadweight/Scripts/InsanityManager.cs) — day progression, catches, fog/lighting, boss spawn & dawn restoration
  * [`RifleShooter.cs`](file:///c:/Users/Angel/Unity%20user%20templates/TEST%20GROUND/Assets/Deadweight/Scripts/RifleShooter.cs), [`IDamageable.cs`](file:///c:/Users/Angel/Unity%20user%20templates/TEST%20GROUND/Assets/Deadweight/Scripts/IDamageable.cs), [`PlayerHealth.cs`](file:///c:/Users/Angel/Unity%20user%20templates/TEST%20GROUND/Assets/Deadweight/Scripts/PlayerHealth.cs)
  * [`ShadowEnemy.cs`](file:///c:/Users/Angel/Unity%20user%20templates/TEST%20GROUND/Assets/Deadweight/Scripts/ShadowEnemy.cs), [`EnemySpawner.cs`](file:///c:/Users/Angel/Unity%20user%20templates/TEST%20GROUND/Assets/Deadweight/Scripts/EnemySpawner.cs), [`BossEnemy.cs`](file:///c:/Users/Angel/Unity%20user%20templates/TEST%20GROUND/Assets/Deadweight/Scripts/BossEnemy.cs)
  * [`CutsceneDialogueManager.cs`](file:///c:/Users/Angel/Unity%20user%20templates/TEST%20GROUND/Assets/Deadweight/Scripts/CutsceneDialogueManager.cs), [`BasementDoor.cs`](file:///c:/Users/Angel/Unity%20user%20templates/TEST%20GROUND/Assets/Deadweight/Scripts/BasementDoor.cs), [`DeadweightHUD.cs`](file:///c:/Users/Angel/Unity%20user%20templates/TEST%20GROUND/Assets/Deadweight/Scripts/DeadweightHUD.cs), [`GameFlowManager.cs`](file:///c:/Users/Angel/Unity%20user%20templates/TEST%20GROUND/Assets/Deadweight/Scripts/GameFlowManager.cs)
* **Editor Wizard:** [`DeadweightSceneSetup.cs`](file:///c:/Users/Angel/Unity%20user%20templates/TEST%20GROUND/Assets/Deadweight/Editor/DeadweightSceneSetup.cs)

---

## 8. Assets and References

### Integrated Project Assets
* `Assets/3rdPerson+Fly/` — Character movement, orbit camera, and aim behavior base
* `Assets/Characters/` — `ERICA T-pose.fbx`, `Erica controller.controller`, `V.fbx`
* `Assets/LowPolyWeapons_LITE/` — `Weapon_02.prefab` rifle
* `Assets/interaction/` — `Rifle_Data.asset`, `Weapon_02_Icon.png`, `UpperBodyMask.mask`, `Outline.cs`
* `Assets/TextMesh Pro/` — HUD typography

### Free External Asset Categories (To Swap Over Placeholders)
* **Environment & Cabin:** Unity Asset Store / itch.io cabin, dock, and woodland props
* **Water & Graveyard Props:** Free water shaders, wooden memory chest, framed photos, flowers, and headstone models (Poly Haven / CGTrader / Meshy)
* **Boss & Monster Rigs:** Mixamo / itch.io humanoid horror silhouettes
* **Audio:** Freesound / itch.io ambient lake waves, heartbeat, whispers, gunshot, splash, and somber piano epilogue track

---

## 9. Testing and Revisions

### Completed Fixes
1. **`RifleAimIdle` 3-Second Arm Drop:** Clip trimmed to `30–31` frames, Animator `RifleAim` **Speed** = `0`, return transition **Has Exit Time** unchecked.
2. **Left-Shoulder ADS & Spine Pitch:** Negative X offsets (`aimPivotOffset.x = -0.5f`, `aimCamOffset.x = -0.4f`, `aimCamOffset.z = -1.4f`), `mixamorig:Spine1` with `invertPitch = true`, gated by `HotbarManager.HasItemTypeEquipped(ItemType.Rifle)`.
3. **Narrative & Boss Loop Revision:** Rebuilt progression around survivor's guilt, day-by-day catch escalation, a struggle-reel Boss encounter at Peak Insanity, an interactive 9-line revelation cutscene explaining the robbery and basement keepsakes, and a peaceful grave-with-flowers ending.

### End-to-End Playtest Checklist
- [ ] Fish Days 1–4 (`4` catches): verify normal fish early (`25%`), body parts at `>= 50%`, and `"Something huge is beneath the dock!"` at `100%`.
- [ ] Cast at `100%`: verify struggle bar pushes back (`bossStruggleDecayRate`) and spawns `BossEnemy` on completion.
- [ ] Defeat Boss with Rifle (`[2]` + `RMB` + `LMB`): verify Boss Health Bar updates, Phase 2 triggers at `< 60%` HP, and defeating the boss opens the 9-line Cutscene Dialogue.
- [ ] Finish Cutscene: verify the boss disappears, dawn lighting/fog clears, and `BasementDoor` unlocks.
- [ ] Open `BasementDoor` (`[E]`): verify keepsakes message and transition to the Grave Epilogue (`AT PEACE — FLOWERS AT THEIR GRAVE`).
