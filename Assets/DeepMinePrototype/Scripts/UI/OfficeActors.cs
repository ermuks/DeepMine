using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    // Screen-space doubles only. The miners in the save never move out of the mine.
    internal sealed class OfficeActors : MonoBehaviour
    {
        internal const int MaxRunners = 20;
        private const float LastExit = 5.52f;
        private sealed class Place
        {
            public WorkerAgent Worker;
            public Actor Actor;
            public StaffHit Hit;
        }

        private sealed class Actor
        {
            public int Variant;
            public CharacterVisualRig Rig;
            public MenuMinerGraphic Surface, Rim;
            public Quaternion Head, Arm, Forearm;
            public float Alpha = 1f;
        }

        private IGameUiHost host;
        private MinerPartAtlas atlas;
        private Actor boss;
        private readonly List<Place> places = new List<Place>();
        private OfficeSocial life;
        private readonly List<Actor> offstage = new List<Actor>();
        private float leftEdge, rightEdge;
        private float annex;
        internal float FloorWidth => annex + 1920;
        internal static float WingFor(int count) => 1088f + 76*Mathf.Min(4,count) + 300*Mathf.Max(0,count-4);
        internal Vector2 FeetAt(int i) => life[i].Feet;
        internal bool TalkingAt(int i) => life[i].Talking;
        internal int LiveModels { get; private set; }
        private RectTransform targets;
        private System.Action<int> inspect;
        private int hovered = -1;
        private RectTransform words;
        private Text line;
        private bool hasLine;
        private CanvasGroup speech;
        private readonly RectTransform[] lanes = new RectTransform[3];
        private OfficeFloorMarks floor;
        private float dot, idleTime;
        private Vector2 desk, door;
        private OfficePan pan;
        private Material silhouette;
        private int focused = -1;
        private float focusTime;
        private MenuMinerGraphic portrait;
        private CharacterVisualRig showing;

        internal int WaitingCount { get; private set; }
        internal bool Hovering => hovered >= 0 && !pan.Dragging;
        internal WorkerAgent WaitingAt(int slot) => (uint)slot < (uint)WaitingCount ? places[slot].Worker : null;
        internal Vector2 FocusFeet => places[focused].Actor.Rig.transform.localPosition;
        internal float BodyDot => dot;
        internal float WorkerDot => dot * CharacterViewManager.WorkerScale;

        internal void Connect(RectTransform targets, OfficePan camera, System.Action<int> inspect)
        {
            pan = camera;
            this.targets = targets;
            this.inspect = inspect;
            silhouette = new Material(Resources.Load<Shader>("DeepMineOfficeRim")) { hideFlags = HideFlags.HideAndDontSave };
            FrameFloor(annex);
            Tick(-1f);
        }

        internal void FrameFloor(float width)
        {
            annex = width;
            var room = (RectTransform)targets.parent;
            life.Frame(annex, -room.anchoredPosition.y / room.localScale.y + 14);
        }

        // Navigate the roster without changing anyone's spot or identity.
        internal void Focus(WorkerAgent target, MenuMinerGraphic view)
        {
            for (int i = 0; i < WaitingCount; ++i)
            {
                if (places[i].Worker != target) continue;
                focused = i;
                portrait = view;
                focusTime = 0;
                Tick(-1);
                return;
            }
        }

        // The canvas projects this same rig into the portrait. This offset only
        // applies while its regular surface is hidden; the next pose clears it.
        internal void ProjectFocus(Vector2 offset)
        {
            places[focused].Actor.Rig.transform.localPosition += (Vector3)offset;
        }

        internal void Unfocus()
        {
            if (focused < 0) return;
            focused = -1;
            showing = null;
            portrait = null;
            Tick(-1);
        }

        internal int RunnerCount { get; private set; }
        internal int ExitedCount { get; private set; }
        internal bool DustVisible => floor.HasDust;
        internal bool LeaderExited { get; private set; }
        internal float LeaderX { get; private set; }
        internal float DoorOpen01 { get; private set; }

        internal static OfficeActors Create(IGameUiHost host, RectTransform behindDesk, RectTransform inFront,
            float dot, Vector2 deskFeet, Vector2 doorFeet, float annexWidth)
        {
            var scene = behindDesk.gameObject.AddComponent<OfficeActors>();
            scene.host = host;
            scene.dot = dot;
            scene.desk = deskFeet;
            scene.door = doorFeet;
            scene.annex = annexWidth;
            scene.life = new OfficeSocial(unchecked((int)host.World.Seed + 53 * host.World.StageRuns));
            scene.floor = Layer("Boot prints", inFront).gameObject.AddComponent<OfficeFloorMarks>();
            scene.floor.raycastTarget = false;
            for (int i = 0; i < scene.lanes.Length; i++) scene.lanes[i] = Layer("Office crew", inFront);
            scene.boss = scene.Cast(0, behindDesk);
            return scene;
        }

        private static RectTransform Layer(string name, RectTransform parent)
        {
            var rt = UiKit.Rect(name, parent);
            rt.pivot = Vector2.zero;
            UiKit.Stretch(rt, 0, 0, 0, 0);
            return rt;
        }

        private Actor Cast(int variant, RectTransform parent)
        {
            var prefabs = host.Catalog?.characterPrefabs;
            if (prefabs == null || prefabs.Length <= variant || prefabs[variant] == null) return null;
            if (atlas == null) atlas = new MinerPartAtlas(office: true);
            var rt = Layer(variant == 0 ? "Office manager" : "Employee", parent);
            var rig = Instantiate(prefabs[variant], rt).GetComponent<CharacterVisualRig>();
            rig.UseDots(atlas, variant);
            rig.ResetPose();
            rig.SetTool(null, ToolStyle.Pickaxe);
            var surface = rt.gameObject.AddComponent<MenuMinerGraphic>();
            surface.Bind(rig);
            return new Actor
            {
                Variant = variant, Rig = rig, Surface = surface,
                Head = rig.Joint(RigJoint.Head).localRotation,
                Arm = rig.Joint(RigJoint.NearUpperArm).localRotation,
                Forearm = rig.Joint(RigJoint.NearForearm).localRotation
            };
        }

        private void OnDestroy()
        {
            atlas?.Dispose();
            if (silhouette != null) Destroy(silhouette);
        }

        private void RefreshWaiting(CrewManager crew)
        {
            // Some callers advance a departure without running a normal
            // office frame first. Size the walk area before assigning newcomers.
            float span=WingFor(crew.ActiveCount);
            if (annex!=span) FrameFloor(span);
            int count = 0;
            hovered = -1;
            var selected = WaitingAt(focused);
            foreach (var worker in crew.Workers)
            {
                if (worker.Dismissing || worker.Dismissed) continue;
                if (count == places.Count)
                {
                    int slot = count;
                    places.Add(new Place { Hit = StaffHit.Create(targets, slot, () => inspect(slot)) });
                }
                Place place = places[count];
                place.Worker = worker;
                life.Seat(count, worker.Id);
                if (place.Hit.Hovered) hovered = count;
                if (worker == selected) focused = count;
                ++count;
            }
            life.SetCount(count);
            if (count == WaitingCount) return;
            for (int i = count; i < WaitingCount; ++i)
            {
                var p = places[i];
                p.Hit.gameObject.SetActive(false);
                Release(p);
                p.Worker = null;
            }
            WaitingCount = count;
        }

        // Only visible staff require skeletons. The anonymous rig can be
        // reused, but position, speech and expression belong to the employee.
        private void Release(Place p)
        {
            var a = p.Actor;
            if (a == null) return;
            Show(a,false);
            offstage.Add(a);
            p.Actor = null;
        }

        private Actor Model(Place p, int variant, int lane)
        {
            if (p.Actor != null && p.Actor.Variant != variant) Release(p);
            if (p.Actor != null) return p.Actor;
            for (int k=offstage.Count-1;k>=0;k--)
            {
                if (offstage[k].Variant != variant) continue;
                p.Actor=offstage[k];
                offstage.RemoveAt(k);
                return p.Actor;
            }
            return p.Actor=Cast(variant,lanes[lane]);
        }

        private static float Ease(float from, float to, float t) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, t));

        private static void Show(Actor actor, bool show)
        {
            if (actor == null) return;
            if (actor.Surface.gameObject.activeSelf != show) actor.Surface.gameObject.SetActive(show);
            if (!show && actor.Rim != null) actor.Rim.gameObject.SetActive(false);
        }

        // Departure time is absolute, including a direct jump to the end when skipping.
        internal void Tick(float departureSeconds)
        {
            atlas?.RefreshEyes(Time.realtimeSinceStartupAsDouble);
            var crew = host.World.Crew;
            RefreshWaiting(crew);
            // In a running mine only the player heads out. The office
            // portraits remain available for managing the same workers.
            RunnerCount = host.World.ContinuousMining ? 0 : Mathf.Min(MaxRunners, WaitingCount);
            ExitedCount = 0;
            floor.Begin(dot);
            var room = (RectTransform)targets.parent;
            leftEdge = -room.anchoredPosition.x / room.localScale.x;
            rightEdge = leftEdge + ((RectTransform)room.parent).rect.width / room.localScale.x;
            LiveModels=0;
            hasLine=false;
            if (departureSeconds < 0f && !DeviceSettings.ReduceMotion)
            {
                if (focused >= 0) focusTime += UiTime.Delta;
                else
                {
                    float step = Mathf.Min(.08f,UiTime.Delta);
                    idleTime += step;
                    life.Step(step, Hovering ? hovered : -1);
                }
            }
            float crowd = Mathf.InverseLerp(1, 10, RunnerCount);
            float leave = RunnerCount == 0 ? 5.18f : Mathf.Lerp(3.06f, 2.05f, crowd);
            Lead(departureSeconds, leave);
            bool selectable = departureSeconds < 0 && focused < 0;
            for (int i = 0; i < WaitingCount; ++i)
            {
                var p = places[i];
                if (p.Hit.gameObject.activeSelf != selectable) p.Hit.gameObject.SetActive(selectable);
                Follow(i, p, departureSeconds, leave, crowd);
            }
            if (words!=null && words.gameObject.activeSelf!=hasLine) words.gameObject.SetActive(hasLine);
        }

        private void Say(OfficeSocial.Visitor v)
        {
            if (v.Conversation>=3.88f)
            {
                floor.Chat(v.Feet.x,v.Feet.y,v.Beat,v.Mood);
                return;
            }
            if (hasLine || v.Feet.x < leftEdge+54 || v.Feet.x > rightEdge-54 ||
                v.Partner.Feet.x < leftEdge || v.Partner.Feet.x > rightEdge) return;
            hasLine=true;
            if(words==null)
            {
                var edge=new Color32(45,30,42,255);
                var cream=new Color32(255,240,203,255);
                var plate=UiKit.Flat("Office talk",lanes[2].parent,edge);
                words=plate.rectTransform;
                speech=words.gameObject.AddComponent<CanvasGroup>();
                speech.blocksRaycasts=false;
                plate.raycastTarget=false;
                UiKit.Place(words,Vector2.zero,Vector2.zero,new Vector2(.5f,0),Vector2.zero,new Vector2(188,44));
                var fill=UiKit.Flat("Paper",words,cream);
                fill.raycastTarget=false;
                UiKit.Stretch(fill.rectTransform,3,3,3,3);
                var tail=UiKit.Flat("Balloon tip",words,edge);
                tail.raycastTarget=false;
                UiKit.Place(tail.rectTransform,new Vector2(.5f,0),new Vector2(.5f,0),Vector2.one*.5f,
                    new Vector2(0,-5),new Vector2(16,16));
                tail.rectTransform.localRotation=Quaternion.Euler(0,0,45);
                var point=UiKit.Flat("Paper tip",words,cream);
                point.raycastTarget=false;
                UiKit.Place(point.rectTransform,new Vector2(.5f,0),new Vector2(.5f,0),Vector2.one*.5f,
                    new Vector2(0,-1),new Vector2(16,16));
                point.rectTransform.localRotation=tail.rectTransform.localRotation;
                line=UiKit.Line(words,"",Theme.F18,edge,TextAnchor.MiddleCenter);
                line.raycastTarget=false;
                UiKit.Stretch(line.rectTransform,8,3,8,3);
            }
            string text=OfficeSocial.Line(v,host.World.Defs.Loc.Current);
            if(line.text!=text)
            {
                line.text=text;
                words.sizeDelta=new Vector2(Mathf.Ceil(line.preferredWidth)+32,44);
            }
            float edgeGap=words.sizeDelta.x*.5f+5;
            words.anchoredPosition=new Vector2(Mathf.Clamp(v.Feet.x,leftEdge+edgeGap,rightEdge-edgeGap),
                v.Feet.y+WorkerDot*MinerDots.Height+3f*dot);
        }

        // Prop captions, the nameplate and the bubble use office coordinates.
        // Leave a clear area around a caption when the player is interacting.
        internal void RespectCaptions(OfficeProp[] props)
        {
            if (!hasLine || speech == null) return;
            Vector2 centre = words.anchoredPosition + new Vector2(0, words.sizeDelta.y * .5f);
            bool covered = false;
            foreach(var prop in props)
            {
                if (!prop.Label.gameObject.activeSelf) continue;
                Vector2 delta = centre - prop.Label.anchoredPosition;
                Vector2 gap = (words.sizeDelta + prop.Label.sizeDelta) * .5f;
                if (Mathf.Abs(delta.x) < gap.x + 6 && Mathf.Abs(delta.y) < gap.y + 14)
                {
                    covered = true;
                    break;
                }
            }
            speech.alpha = covered ? 0 : 1;
        }

        private void Lead(float t, float leave)
        {
            bool solo = RunnerCount == 0;
            float arrive = solo ? 3.18f : leave - 1f;
            float open = arrive + (solo ? 1.1f : .54f);
            float close = solo ? leave : LastExit;
            DoorOpen01 = Ease(arrive + .18f, open, t) * (1f - Ease(close + .04f, 5.96f, t));
            LeaderExited = t >= leave;
            Show(boss, !LeaderExited);
            if (LeaderExited || boss == null)
            {
                LeaderX = LeaderExited ? door.x : desk.x;
                return;
            }

            float launch = solo ? .52f : .23f;
            float run = Mathf.InverseLerp(launch, arrive, t);
            float reach = Ease(arrive - .04f, arrive + .18f, t) * (1f - Ease(arrive + .21f, open, t));
            float cross = Ease(open, leave, t);
            float windup = Ease(0f, launch, t) * (1f - Ease(launch, launch + .16f, t));
            // Step down behind the opaque drawers. Boots must already be on the
            // floor when they pass the edge, even at the fastest crew timing.
            float x = Mathf.Lerp(desk.x, door.x - 13f * dot, run) - windup * dot;
            float y = Mathf.Lerp(desk.y, door.y, Ease(desk.x + 8f * dot, desk.x + 31f * dot, x));
            LeaderX = Mathf.Lerp(x, door.x, cross);
            float depth = Ease(.38f, 1f, cross);
            // The knob is just out of reach. Peak when it turns, land before crossing.
            float hop = Mathf.Clamp01((t - arrive + .015f) / .39f);
            y += (10f * 4f * hop * (1f - hop) + depth * 6f) * dot;
            bool moving = (run > 0f && run < 1f) || cross > 0f;
            float nod = t < 0f ? Nod(idleTime) : windup * 12f;
            var expression = MinerExpression.Normal;
            if (t<0 && !DeviceSettings.ReduceMotion)
            {
                float beat = idleTime%23f;
                expression=beat<2.8f ? MinerExpression.Smile : beat>18 && beat<20 ? MinerExpression.Sleepy :
                    beat>8 && beat<10 ? MinerExpression.Proud : MinerExpression.Normal;
            }
            Pose(boss, new Vector2(LeaderX, y), 1, moving, LeaderX - desk.x, idleTime + Mathf.Max(0f, t),
                depth, nod, reach, dot, expression);
            if (LeaderX > desk.x + 33f * dot) floor.Mark(new Vector2(LeaderX, door.y), depth, -1f, leader:true);
        }

        private void Follow(int i, Place p, float t, float leave, float crowd)
        {
            // Walk out from the same spots where everyone was waiting. The
            // cinematic limit applies to runners alone, never to the lobby.
            bool joining = t >= 0 && i < RunnerCount;
            float order = RunnerCount > 1 ? i / (float)(RunnerCount - 1) : 0f;
            float begin = Mathf.Lerp(leave + .07f, LastExit - 1.84f, order);
            float end = i == RunnerCount - 1 ? LastExit : begin + Mathf.Lerp(1.62f, 1.3f, crowd);
            if (joining && t >= end)
            {
                ++ExitedCount;
                Show(p.Actor, false);
                return;
            }

            bool running = joining && t >= begin;
            bool highlighted = t < 0 && focused < 0 && Hovering && hovered == i;
            var visitor = life[i];
            float x=visitor.Feet.x, y=visitor.Feet.y;
            int facing=visitor.Facing;
            float now=idleTime + Mathf.Max(0f,t) + i*1.57f;
            if (t<0 && focused<0)
                p.Hit.Place(x, y, dot, highlighted, p.Worker, host.World.Defs.Loc.IsKorean);

            float progress = Mathf.InverseLerp(begin, end, t);
            // Runners from distant rooms enter from beyond the camera edge.
            // Do not sweep the full width of a hundred-person wing in a second.
            float start = Mathf.Max(x, -560);
            float distance = (door.x-start)*progress;
            float shownX = running ? start+distance : x;
            if (focused != i && !highlighted && (shownX < leftEdge-245 || shownX > rightEdge+245))
            {
                Release(p);
                return;
            }
            var actor=Model(p,Mathf.Clamp(p.Worker.Variant,1,6),(i+1)%lanes.Length);
            if (actor == null) return;
            actor.Rig.SetStars(p.Worker.Stars);
            ++LiveModels;
            Show(actor, true);
            if (!running)
            {
                bool walking = t<0 && !highlighted && focused<0 && visitor.Walking;
                if (joining && t > .3f + .10f*i) facing=1;
                bool speaking = t<0 && focused<0 && !highlighted && !DeviceSettings.ReduceMotion && visitor.Speaking;
                if (focused==i) now+=focusTime;
                float nod=walking ? 0f : Nod(speaking ? visitor.Beat : now);
                if(speaking && !Hovering && host.BubblesEnabled) Say(visitor);
                var mood=t>=0 ? MinerExpression.Normal : visitor.Mood;
                Pose(actor,visitor.Feet,facing,walking,visitor.Distance,now,0f,nod,0f,WorkerDot,mood);
                floor.Mark(visitor.Feet,0f,-1f);
                ShowFocus(actor,i,highlighted);
                return;
            }

            float depth=Ease(.88f,1f,progress);
            float lane=door.y-(i%lanes.Length)*4.5f*dot;
            y=Mathf.Lerp(y,lane,Ease(0,.42f,progress));
            var feet=new Vector2(shownX,Mathf.Lerp(y,door.y,Ease(.75f,.94f,progress))+depth*6f*dot);
            actor.Surface.enabled=true;
            if(actor.Rim!=null && actor.Rim.gameObject.activeSelf) actor.Rim.gameObject.SetActive(false);
            Pose(actor,feet,1,true,distance+i*6.2f*WorkerDot,now,depth,0f,0f,WorkerDot,MinerExpression.Normal);
            float dust=RunnerCount>=8 && depth==0f ? Mathf.Repeat(distance/(WorkerDot*19f)+i*.31f,1f) : -1f;
            floor.Mark(feet,depth,dust);
        }

        private void ShowFocus(Actor actor, int slot, bool highlighted)
        {
            if (highlighted && actor.Rim == null)
            {
                var rt = Layer("Worker silhouette", (RectTransform)actor.Surface.transform.parent);
                rt.SetSiblingIndex(actor.Surface.transform.GetSiblingIndex());
                actor.Rim = rt.gameObject.AddComponent<MenuMinerGraphic>();
                actor.Rim.BindRim(actor.Rig, silhouette, WorkerDot * .65f);
            }
            if (actor.Rim != null)
            {
                if (actor.Rim.gameObject.activeSelf != highlighted) actor.Rim.gameObject.SetActive(highlighted);
                if (highlighted) actor.Rim.SetVerticesDirty();
            }
            // The actual articulated worker stays in the room at the same foot
            // position. Draw that pose once above the translucent scrim.
            actor.Surface.enabled = focused != slot;
            if (focused != slot) return;
            if (showing != actor.Rig)
            {
                portrait.Bind(actor.Rig);
                showing = actor.Rig;
            }
            portrait.SetVerticesDirty();
        }

        private static float Nod(float time)
        {
            float beat = time % 4.6f;
            return DeviceSettings.ReduceMotion ? 0f : Mathf.Sin(beat * 11f) * Mathf.Exp(-beat * 2f) * 11f;
        }

        private void Pose(Actor actor, Vector2 feet, int facing, bool walking, float distance, float now,
            float depth, float nod, float reach, float size, MinerExpression mood)
        {
            var rig = actor.Rig;
            var head = rig.Joint(RigJoint.Head);
            var arm = rig.Joint(RigJoint.NearUpperArm);
            var forearm = rig.Joint(RigJoint.NearForearm);
            head.localRotation = actor.Head;
            arm.localRotation = actor.Arm;
            forearm.localRotation = actor.Forearm;
            rig.transform.localPosition = feet;
            rig.transform.localScale = Vector3.one * (size * MinerPartAtlas.Ppu * (1f - depth * .56f));
            rig.transform.localRotation = Quaternion.Euler(0f, 0f, walking && depth == 0f ? -5f * facing : 0f);
            // The ladder clip is the rig's rear view. Turn away as the boots cross the sill.
            var state = depth > .1f ? AnimState.Ladder : walking ? AnimState.Walk : AnimState.Idle;
            float gait = Mathf.Repeat(distance / (size * 19f), 1f);
            rig.SetOfficeExpression(mood,DeviceSettings.ReduceMotion);
            rig.Pose(state, facing, gait, now, 0f, host.World.Defs.Balance.swingImpactFraction, Vector2.right);
            if (rig.toolRenderer.enabled) rig.toolRenderer.enabled = false;
            float alpha = 1f - Ease(.52f, 1f, depth);
            if (actor.Alpha != alpha) rig.SetAlpha(actor.Alpha = alpha);
            actor.Head = head.localRotation;
            actor.Arm = arm.localRotation;
            actor.Forearm = forearm.localRotation;
            if (nod != 0f) head.localRotation *= Quaternion.Euler(0f, 0f, -nod);
            if (reach > 0f)
            {
                arm.localRotation = Quaternion.Lerp(actor.Arm, Quaternion.Euler(0f, 0f, 90f), reach);
                forearm.localRotation = Quaternion.Lerp(actor.Forearm, Quaternion.Euler(0f, 0f, 45f), reach);
            }
            actor.Surface.SetVerticesDirty();
        }
    }

    // One canvas mesh for the ambient details behind all the moving rigs.
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class OfficeFloorMarks : MaskableGraphic
    {
        private struct MarkData { public Vector2 Feet; public float Depth, Puff; public bool Leader; }
        private readonly List<MarkData> marks = new List<MarkData>();
        private float dot;
        private struct Bubble { public Vector2 Tip; public int Dots; public MinerExpression Mood; }
        private readonly List<Bubble> bubbles = new List<Bubble>(6);
        internal bool HasDust { get; private set; }

        internal void Begin(float dotSize)
        {
            dot = dotSize;
            marks.Clear();
            bubbles.Clear();
            HasDust = false;
            SetVerticesDirty();
        }

        internal void Mark(Vector2 feet, float depth, float puff, bool leader=false)
        {
            marks.Add(new MarkData { Feet = feet, Depth = depth, Puff = puff, Leader = leader });
            if (puff >= 0f) HasDust = true;
        }

        internal void Chat(float x,float y,float beat,MinerExpression mood)
        {
            bubbles.Add(new Bubble { Tip=new Vector2(x-.5f*dot,y+dot*(MinerDots.Height*CharacterViewManager.WorkerScale+3)),
                Dots=Mathf.Min(3,1+(int)(beat*3.5f)), Mood=mood });
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            foreach(var bubble in bubbles)
            {
                var speaker=bubble.Tip;
                Color32 ink = new Color32(54, 37, 52, 255), paper = new Color32(255, 243, 215, 255);
                float cx = speaker.x, cy = speaker.y;
                Quad(mesh, cx - 5 * dot, cy, 11, 5, ink);
                Quad(mesh, cx - 4 * dot, cy - dot, 9, 7, ink);
                Quad(mesh, cx, cy - 2 * dot, 2, 2, ink);
                Quad(mesh, cx - 4 * dot, cy + dot, 9, 3, paper);
                Quad(mesh, cx - 3 * dot, cy, 7, 5, paper);
                Quad(mesh, cx, cy - dot, 1, 1, paper);
                if(bubble.Mood==MinerExpression.Surprised || bubble.Mood==MinerExpression.Angry)
                {
                    Quad(mesh,cx,cy+2*dot,1,3,ink);
                    Quad(mesh,cx,cy,1,1,ink);
                }
                else if(bubble.Mood==MinerExpression.Smile)
                {
                    Color32 rose=new Color32(215,78,70,255);
                    Quad(mesh,cx-2*dot,cy+3*dot,2,1,rose);
                    Quad(mesh,cx+dot,cy+3*dot,2,1,rose);
                    Quad(mesh,cx-2*dot,cy+2*dot,5,1,rose);
                    Quad(mesh,cx-dot,cy+dot,3,1,rose);
                    Quad(mesh,cx,cy,1,1,rose);
                }
                else for(int i=0;i<bubble.Dots;i++) Quad(mesh,cx+(2*i-2)*dot,cy+2*dot,1,1,ink);
            }
            for (int i = 0; i < marks.Count; i++)
            {
                var mark = marks[i];
                float x = mark.Feet.x, y = mark.Feet.y;
                var shade = new Color32(36, 21, 38, (byte)(92f * (1f - mark.Depth)));
                int half = mark.Leader ? 7 : 6;
                Quad(mesh, x - half * dot, y, 2*half, 1, shade);
                Quad(mesh, x - (half-2)*dot, y - dot, 2*(half-2), 1, shade);
                float age = mark.Puff;
                if (age < 0f) continue;
                // Each puff hangs at a previous footfall, expands and lifts.
                float px = x - dot * (5f + 19f * age);
                float py = y + dot * (4f * age - 1f);
                float fade = 1f - age;
                var dust = new Color32(255, 220, 169, (byte)(202f * fade));
                var shadeDust = new Color32(230, 167, 120, (byte)(134f * fade));
                int size = age < .22f ? 2 : 4;
                Quad(mesh, px - dot, py, size + 2, 1, shadeDust);
                Quad(mesh, px, py + dot, size, 1, dust);
                Quad(mesh, px + dot, py + 2f * dot, size - 1, 1, dust);
                Quad(mesh, px - 2f * dot, py + (2f + age * 2f) * dot, 1, 1, dust);
            }
        }

        private void Quad(VertexHelper mesh, float x, float y, int width, int height, Color32 tint)
        {
            float r = x + width * dot, t = y + height * dot;
            int i = mesh.currentVertCount;
            mesh.AddVert(new Vector3(x, y), tint, Vector2.zero);
            mesh.AddVert(new Vector3(x, t), tint, Vector2.zero);
            mesh.AddVert(new Vector3(r, t), tint, Vector2.zero);
            mesh.AddVert(new Vector3(r, y), tint, Vector2.zero);
            mesh.AddTriangle(i, i + 1, i + 2);
            mesh.AddTriangle(i, i + 2, i + 3);
        }
    }
}
