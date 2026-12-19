using System;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace DeepMine
{
    // Optional replay for an isolated copy of a running save. Inject after presentation:
    // a click should refer to the scene that the player saw, even while following.
    [DefaultExecutionOrder(8000)]
    public sealed class ContinueRedirectReview : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartReview()
        {
            if (!Application.isBatchMode || GameBootstrap.HasArg("-runTests") ||
                !GameBootstrap.HasArg("-dmRedirectReview")) return;
            GameBootstrap.Instance.gameObject.AddComponent<ContinueRedirectReview>();
        }

        private GameBootstrap boot;
        private GameWorld w;
        private PlayerAgent player;
        private Mouse mouse;
        private Keyboard keyboard;
        private string dir, scenario;
        private readonly StringBuilder rows = new StringBuilder();
        private readonly StringBuilder events = new StringBuilder();
        private int frame = -12, requests, accepted, errors, misses, hits, downUntil, startPlacement;
        private int next;
        private PlayerCommand issued;
        private void OnIssue(PlayerCommand command)
        {
            issued = command;
            Note("issue",command.AimX,command.AimY,command.StrikeX,command.StrikeY,command.Serial.ToString());
        }
        private Vector2 pointer;
        private WorldPoint down;
        private bool following;
        private double startTime, clockStart;
        private bool liveClock, released;
        private int[] schedule;
        private Vector2[] targets;
        internal bool Finished { get; private set; }
        internal string Result { get; private set; }

        internal string Pattern;
        private void Start()
        {
            boot = GameBootstrap.Instance;
            dir = GameBootstrap.Arg("-dmRedirectReview");
            string save = GameBootstrap.Arg("-dmSaveDir");
            if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(save) ||
                !Path.GetFullPath(save).StartsWith(Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase) || !File.Exists(Path.Combine(save,"slot0.json")) ||
                GameBootstrap.ActiveSaveDir != save || boot.World.StagePhase != StagePhase.Running)
            {
                End("Missing isolated running save");
                return;
            }
            if(Pattern!=null)dir=Path.Combine(dir,Pattern);
            Directory.CreateDirectory(dir);
            // Batch rendering can exceed 1,000 fps. Keep live input intervals in
            // wall time even if the platform ignores the requested frame rate.
            liveClock = !GameBootstrap.FixedStep && !GameBootstrap.HasArg("-runTests");
            if (liveClock) Application.targetFrameRate = 60;
            boot.AutosaveEnabled = false;
            w = boot.World;
            player = w.Player;
            startPlacement = player.Motor.PlacementSerial;
            scenario = Pattern ?? GameBootstrap.Arg("-dmRedirectSet") ?? "follow";
            following = scenario == "follow" || scenario=="ceiling";
            AutomationInput.Isolate("redirect review");
            Application.runInBackground = true;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            mouse = InputSystem.AddDevice<Mouse>(AutomationInput.InjectedPrefix+"Route");
            keyboard = InputSystem.AddDevice<Keyboard>(AutomationInput.InjectedPrefix+"Route");
            if (boot.MenuOpen) boot.CloseMainMenu();
            if (boot.IsPaused) boot.TogglePause();
            boot.SetSpeed(1);
            boot.CameraCtl.LookAt(player.Motor.X, player.Motor.Y + 1);
            pointer = new Vector2(ViewSize.Width / 2, ViewSize.Height / 2);
            boot.StageAimIssued += OnIssue;
            player.CommandFailed += Failure;
            w.Struck += OnStrike;
            rows.AppendLine("frame,sim,dt,simMs,x,y,drawX,drawY,camX,camY,face,mode,swing,cmd,phase,aimX,aimY,hitX,hitY,pending,hits,hp,load,following");
            events.AppendLine("frame,event,sim,x,y,a,b,detail");
            double x = player.Motor.X, y=player.Motor.Y;
            Vector2 P(float dx,float dy) => new Vector2((float)x+dx,(float)y+dy);
            // Upper faces on both sides of a shaft, alternating with low clicks.
            var r = P(1.365f,1.155f);
            var l = P(-1.565f,1.355f);
            var upper = P(-1.405f,3.195f);
            var low = P(-.775f,-.515f);
            var side = P(1.125f,.525f);
            if(scenario=="pair")
            {
                targets=new[]{P(.235f,4.525f),P(.735f,3.305f)};
                schedule=new[]{0,9};
            }
            else if(scenario=="repeat")
            {
                targets=new[]{upper,upper,upper,upper,upper,upper};
                schedule=new[]{0,2,4,6,8,10};
            }
            else if (scenario=="burst")
            {
                targets=new[]{P(1.275f,1.105f),P(-1.335f,1.105f),P(1.275f,1.105f),P(-1.335f,1.105f),P(-1.545f,.625f)};
                schedule=new[]{0,2,4,6,8};
            }
            else if (scenario=="ceiling")
            {
                targets=new[]{r,P(1.545f,1.265f),P(1.705f,1.345f),P(1.855f,1.365f),P(1.995f,1.465f),P(2.115f,1.555f)};
                schedule=new[]{0,15,28,42,56,72};
            }
            else
            {
                targets=new[]{upper,side,l,r,low,upper,upper,r,l,side,upper,r};
                schedule=new[]{0,5,11,17,24,30,34,39,46,52,58,65};
            }
            Note("load",x,y,w.StageNumber,w.Crew.Workers.Count,scenario);
            Send(false);
        }

        private void Send(bool pressed)
        {
            var m=new MouseState{position=pointer}.WithButton(MouseButton.Left,pressed);
            InputSystem.QueueStateEvent(mouse,m);
            InputSystem.QueueStateEvent(keyboard, following ? new KeyboardState(Key.Space) : new KeyboardState());
        }

        private void Note(string key,double x,double y,double a,double b,string extra="")
        {
            events.AppendLine(FormattableString.Invariant($"{frame},{key},{w.Clock.SimTime:F4},{x:F5},{y:F5},{a:F5},{b:F5},{extra}"));
        }

        private void Failure(PlayerCommand c)
        {
            ++errors;
            Note("fail",player.Motor.X,player.Motor.Y,c.AimX,c.AimY,c.FailKey);
        }

        private void OnStrike(Agent a,MiningShape shape,StrikeResult result)
        {
            if (!a.IsPlayer) return;
            ++hits;
            Note("strike",(shape.CenterX+.5)*WorldConstants.CellSize,(shape.CenterY+.5)*WorldConstants.CellSize,
                player.Motor.X,player.Motor.Y,result.Removed.ToString());
        }

        private void LateUpdate()
        {
            if (Finished || w==null) return;
            var m=player.Motor;
            var cam=boot.CameraCtl;
            if (frame==0)
            {
                boot.SetSpeed(10);
                startTime=w.Clock.SimTime;
                clockStart=Time.unscaledTimeAsDouble;
            }
            if(frame>=0)
            {
                RenderView.RootOf(player,w,out double x,out double y);
                var c=player.Queue.Count>0 ? player.Queue[player.Queue.Count-1] : player.Current;
                rows.AppendLine(FormattableString.Invariant($"{frame},{w.Clock.SimTime:F4},{Time.unscaledDeltaTime:F5},{boot.LastSimMs:F3},{m.X:F4},{m.Y:F4},{x:F4},{y:F4},{cam.FocusX:F4},{cam.FocusY:F4},{m.Facing},{m.Mode},{player.IsSwinging},{c?.Serial},{c?.Phase},{c?.AimX:F4},{c?.AimY:F4},{c?.StrikeX},{c?.StrikeY},{player.PendingCount},{hits},{player.Stamina:F3},{player.Backpack.Fill01:F4},{cam.Following}"));
                int tick = liveClock ? (int)((Time.unscaledTimeAsDouble-clockStart)*60+.5) : frame;
                if(released)
                {
                    double dx=(issued?.AimX??-1000)-down.x,dy=(issued?.AimY??-1000)-down.y;
                    var q=cam.ScreenToWorld(pointer);
                    string reason = issued?.Phase.ToString();
                    if (issued == null)
                    {
                        var material = StageDigAim.Classify(w,player,down.CellX,down.CellY);
                        bool resolved = StageDigAim.Resolve(w,player,down.x,down.y,out _,out _,out var why,out _,out _);
                        reason = !player.CanStartMining ? "resources" :
                            boot.Hud.PointerOverUi ? "interface" : material+"/"+(resolved ? "available" : why.ToString());
                    }
                    Note("up",q.x,q.y,issued?.AimX??-1000,issued?.AimY??-1000,reason);
                    if(issued!=null && issued.Aimed)
                    {
                        accepted++;
                        if(dx*dx+dy*dy>.0004) misses++;
                    }
                    released=false;
                    downUntil=0;
                }
                if(downUntil==0 && next<schedule.Length && tick>=schedule[next])
                {
                    Vector2 target=targets[next];
                    pointer=cam.Cam.WorldToScreenPoint(GameBootstrap.Origin.ToUnity(target.x,target.y,0));
                    down=cam.ScreenToWorld(pointer);
                    Note("down",down.x,down.y,m.X,m.Y,player.CanStartMining?
                        StageDigAim.Classify(w,player,down.CellX,down.CellY).ToString():"not-ready");
                    issued=null;
                    requests++;
                    downUntil=tick+(scenario=="burst" || scenario=="pair" || scenario=="repeat"?1:scenario=="ceiling"?3:next%2==0?2:3);
                    ++next;
                    Send(true);
                }
                else if(downUntil>0 && tick>=downUntil)
                {
                    Send(false);
                    released=true;
                }
                if (GameBootstrap.HasArg("-dmRedirectFrames") && frame<=42 && (scenario=="pair" || scenario=="follow"))
                    ViewSize.Capture(Path.Combine(dir,frame.ToString("D3")+".png"));
                bool settled = downUntil==0 && player.PendingCount==0 && !player.IsSwinging;
                if(tick>=120 && (!liveClock || settled || tick>=300))
                {
                    bool live=(!liveClock || settled) && errors==0 && misses==0 && boot.SpeedMultiplier==10 && m.PlacementSerial==startPlacement && requests==targets.Length && hits>0 &&
                              w.Clock.SimTime>startTime && accepted>0;
                    File.WriteAllText(Path.Combine(dir,"frames.csv"),rows.ToString());
                    File.WriteAllText(Path.Combine(dir,"clicks.csv"),events.ToString());
                    File.WriteAllText(Path.Combine(dir,"run.json"),
                        FormattableString.Invariant($"{{\"stage\":{w.StageNumber},\"crew\":{w.Crew.Count},\"speed\":{boot.SpeedMultiplier},\"elapsed\":{w.Clock.SimTime-startTime:F4},\"clicks\":{requests},\"active\":{accepted},\"offsets\":{misses},\"failures\":{errors},\"hits\":{hits}}}"));
                    End(live ? null : "Replay did not exercise the running mine");
                }
            }
            frame++;
        }

        private void End(string error)
        {
            Finished=true;
            Result=error;
            if(w!=null){boot.StageAimIssued-=OnIssue;player.CommandFailed-=Failure;w.Struck-=OnStrike;}
            if (!GameBootstrap.HasArg("-runTests")) Application.Quit(error==null?0:4);
        }
    }
}
