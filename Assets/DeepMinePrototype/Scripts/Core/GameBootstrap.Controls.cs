using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace DeepMine
{
    public sealed partial class GameBootstrap
    {
        /// <summary>
        /// The two camera modes. Free (C): the cursor stays in the window, the view moves while the cursor is at a window
        /// edge, and it no longer follows my miner. Follow (V, or C again): the cursor is free, the edges do nothing, the
        /// view is on my miner.
        /// </summary>
        private void SetFreeCamera(bool on)
        {
            cursorConfined = on;
            ApplyPointerControl();
            if (on)
            {
                cameraCtl.Unfollow();
            }
            else
            {
                cameraCtl.ReturnToPlayer();
            }
            InputProbe.Log("free_camera " + on);
        }

        /// <summary>Applies the camera mode's cursor rule while the game has focus, and sets up edge scrolling and the pointer lean.</summary>
        private void ApplyPointerControl()
        {
            // The cursor is free unless the player asked for it to stay in the window (C).
            Cursor.lockState = pointerControl && cursorConfined && Application.isFocused ? CursorLockMode.Confined : CursorLockMode.None;
            if (cameraCtl != null && defs != null)
            {
                cameraCtl.EdgeScrollEnabled = pointerControl && cursorConfined && !menuOpen && !systemWasOpen;
                cameraCtl.PointerLeanEnabled = pointerControl && !menuOpen && !systemWasOpen;
                cameraCtl.EdgeScrollPixels = defs.Balance.edgeScrollPixels;
                cameraCtl.EdgeScrollSpeedScreens = defs.Balance.edgeScrollScreensPerSecond;
            }
        }

        /// <summary>
        /// Space, read once per frame: held, the view follows my miner (CameraController.FollowHeld; a drag of the view wins
        /// while it lasts). blocked: the main screen, a question or a text field has the keyboard; a Space held then does
        /// nothing until it is pressed again.
        /// </summary>
        private void ApplyFollowHold(bool blocked)
        {
            bool held = moveInput.FollowHold.IsPressed();
            followLatched = held && (followLatched || blocked);
            bool on = held && !followLatched && !blocked;
            if (on != followWasOn)
            {
                followWasOn = on;
                InputProbe.Log("follow_hold " + on);
            }
            cameraCtl.FollowHeld = on;
        }

        /// <summary>
        /// One press of Esc acts on the topmost thing only (EscRouter; D9 N5, storyboard S7). With the system panel open
        /// it never reaches what is behind the panel. Orders already given are not cancelled by Esc: that is the queue
        /// chip's cross.
        /// </summary>
        private void HandleEsc(bool confirm, bool text)
        {
            if (!confirm && !text && !menuOpen && !hud.Front.SystemOpen && hud.Panels.Open == PanelId.None && hud.Front.StageBack())
            { return; }
            EscState s = new EscState();
            s.Page = hud.Front.Sys.Page;
            s.Confirm = confirm;
            s.MainMenu = menuOpen;
            s.TextField = text;
            s.Drag = hud.DragActive != null && hud.DragActive();
            s.Transient = hud.TransientOpen;
            s.ToolMode = mode != InteractionMode.Normal;
            s.Sheet = hud.Panels.Open != PanelId.None;
            switch (EscRouter.Route(s))
            {
                case EscTarget.PanelConfirm:
                case EscTarget.Confirm:
                    hud.Front.CloseConfirm();
                    break;
                case EscTarget.PanelBack:
                case EscTarget.PanelClose:
                    hud.Front.SystemBack();
                    if (InputProbe.Enabled)
                    {
                        InputProbe.Log("system_panel " + hud.Front.Sys.Page);
                    }
                    break;
                case EscTarget.TextField:
                    if (EventSystem.current != null)
                    {
                        EventSystem.current.SetSelectedGameObject(null);
                    }
                    break;
                case EscTarget.Drag:
                    if (hud.CancelDrag != null)
                    {
                        hud.CancelDrag();
                    }
                    break;
                case EscTarget.Transient:
                    hud.CloseTransient();
                    break;
                case EscTarget.ToolStep:
                    break;
                case EscTarget.ToolMode:
                    SetMode(InteractionMode.Normal);
                    break;
                case EscTarget.Sheet:
                    hud.Panels.Close();
                    break;
                case EscTarget.OpenPanel:
                    hud.Front.OpenSystem(SystemPage.Main);
                    InputProbe.Log("system_panel Main");
                    break;
            }
        }

        private void HandleGlobalKeys()
        {
            bool system = hud.Front.SystemOpen;
            bool confirm = hud.Front.ConfirmOpen;
            bool text = hud.KeyboardCaptured;
            ApplyFollowHold(InputGate.GameInputBlocked(menuOpen, system, confirm, text));
            if (hud.Front.StaffOpen || hud.Front.WorkshopOpen || hud.Front.OilEndingOpen || hud.Front.MarketOpen || hud.Front.ShiftReportOpen)
            {
                if (!text && input.Cancel.WasPressedThisFrame()) hud.Front.StageBack();
                return;
            }
            if (menuOpen && !confirm && !text && (input.Settings.WasPressedThisFrame() ||
                (hud.Front.MenuAudioOpen && input.Cancel.WasPressedThisFrame())))
            {
                hud.Front.ToggleMenuAudio();
                return;
            }
            if (input.Cancel.WasPressedThisFrame())
            {
                HandleEsc(confirm, text);
            }
            if (menuOpen || confirm || text)
            {
                // The main screen, a question and a text field take every other key.
                return;
            }
            if (system)
            {
                // Behind the system panel the game's keys are off. P still pauses (as it did behind the old settings
                // sheet) and F10 switches between the panel's settings and the game.
                if (input.Pause.WasPressedThisFrame())
                {
                    TogglePause();
                }
                if (input.Settings.WasPressedThisFrame())
                {
                    hud.Front.ToggleSystemSettings();
                }
                return;
            }
            if (!world.StageRules && input.Recall.WasPressedThisFrame())
            {
                RecallPlayer();
            }
            if (!world.StageRules && input.Upgrades.WasPressedThisFrame())
            {
                hud.Panels.Toggle(PanelId.Skills);
            }
            if (!world.StageRules && input.Build.WasPressedThisFrame())
            {
                hud.Panels.Toggle(PanelId.Build);
            }
            if (!world.StageRules && input.Recruit.WasPressedThisFrame())
            {
                hud.Panels.Toggle(PanelId.Recruit);
            }
            if (!world.StageRules && input.Crew.WasPressedThisFrame())
            {
                hud.Panels.Toggle(PanelId.Crew);
            }
            if (input.MapToggle.WasPressedThisFrame())
            {
                if (world.StageRules && hud.Front.ColonyButtonRect != null) hud.Front.ToggleColonyMap();
                else hud.Panels.Toggle(PanelId.Map);
            }
            if (input.Log.WasPressedThisFrame())
            {
                hud.Panels.Toggle(PanelId.Log);
            }
            if (input.Settings.WasPressedThisFrame())
            {
                // Settings are a page of the system panel now (storyboard S7 3): F10 goes straight to it.
                hud.Front.OpenSystem(SystemPage.Settings);
            }
            if (input.Pause.WasPressedThisFrame())
            {
                TogglePause();
            }
            if (input.FocusPlayer.WasPressedThisFrame())
            {
                hud.NoteKeyUsed(GameAction.FocusPlayer);
                SetFreeCamera(false);
            }
            if (input.QuickSave.WasPressedThisFrame())
            {
                SaveGame();
            }
            if (input.QuickLoad.WasPressedThisFrame())
            {
                LoadGame();
            }
            if (input.Debug.WasPressedThisFrame())
            {
                hud.TogglePerf();
            }
            if (input.HideHud.WasPressedThisFrame())
            {
                hud.ToggleChrome();
            }
            if (input.ConfineCursor.WasPressedThisFrame())
            {
                SetFreeCamera(!cursorConfined);
                hud.ShowToast(defs.Loc.T(cursorConfined ? "toast.cursor_confined" : "toast.cursor_free"), Theme.Cyan);
            }
            if (!world.StageRules && input.CallAll.WasPressedThisFrame())
            {
                for (int i = 0; i < world.Crew.Workers.Count; i++)
                {
                    world.Crew.Call(world.Crew.Workers[i]);
                }
            }
        }

        public void SetMode(InteractionMode m)
        {
            if (m != mode)
            {
                InputProbe.Log("tool " + m);
            }
            mode = m;
            leftGesture.Cancel();
            cameraCtl.ExternalDrag = false;
            modeHint = "";
            cursor.HideBuild();
            cursor.HideRect();
            cursor.HideBrush();
        }

        public void TogglePause()
        {
            paused = !paused;
            world.Clock.Paused = paused;
        }

        public void SetSpeed(float multiplier)
        {
            speed = Mathf.Clamp(multiplier, 0.1f, 50f);
            // Game time still owed at the old speed is not run at the new one.
            stepDebt = Math.Min(stepDebt, SimStep);
            recentCapacity = 0;
            // Speeds up to the unlocked one (economy.speed) are the player's; anything faster is a developer tool.
            if (speed > (world != null ? world.UnlockedSpeed : 1) + 0.01f)
            {
                world.DevToolsUsed = true;
            }
        }
    }
}
