namespace DeepMine
{
    public enum SystemPage : byte
    {
        Closed,
        Main,
        Settings,
        Controls,
        /// <summary>The saves the player keeps: save now, load one, delete one.</summary>
        Saves
    }

    /// <summary>
    /// The left system panel's pages (storyboard S7): closed, the main list, settings under it, controls under settings.
    /// State only; FrontEnd draws it. The game goes on behind it (D11 P4), so nothing here touches the clock.
    /// </summary>
    public sealed class SystemPanelState
    {
        public SystemPage Page { get; private set; }

        public bool Open
        {
            get { return Page != SystemPage.Closed; }
        }

        public void Show(SystemPage page)
        {
            Page = page;
        }

        public void Close()
        {
            Page = SystemPage.Closed;
        }

        /// <summary>Esc inside the panel: one level up, and out of the panel from its main list.</summary>
        public void Back()
        {
            switch (Page)
            {
                case SystemPage.Controls:
                    Page = SystemPage.Settings;
                    break;
                case SystemPage.Settings:
                case SystemPage.Saves:
                    Page = SystemPage.Main;
                    break;
                default:
                    Page = SystemPage.Closed;
                    break;
            }
        }

        /// <summary>F10: straight to settings, and away again when settings are what is showing.</summary>
        public void ToggleSettings()
        {
            Page = Page == SystemPage.Settings ? SystemPage.Closed : SystemPage.Settings;
        }
    }

    /// <summary>What one press of Esc acts on. Exactly one thing: the topmost.</summary>
    public enum EscTarget : byte
    {
        None,
        /// <summary>A question asked from inside the system panel.</summary>
        PanelConfirm,
        /// <summary>A page under the system panel's main list.</summary>
        PanelBack,
        PanelClose,
        /// <summary>A question outside the panel (main screen, old settings sheet).</summary>
        Confirm,
        TextField,
        Drag,
        /// <summary>A popover, a menu, or the hidden HUD coming back.</summary>
        Transient,
        /// <summary>A tool's half-made step: lift or bridge start point.</summary>
        ToolStep,
        ToolMode,
        Sheet,
        OpenPanel
    }

    public struct EscState
    {
        public SystemPage Page;
        public bool Confirm;
        public bool MainMenu;
        public bool TextField;
        public bool Drag;
        public bool Transient;
        public bool ToolStep;
        public bool ToolMode;
        public bool Sheet;
    }

    /// <summary>
    /// The Esc order (D9 N5, storyboard S7): with the system panel open, Esc stays inside it (question, page, main list,
    /// close) and never reaches what is behind. With it closed: question, text field, drag, popover, tool step, tool,
    /// sheet, and only then the panel opens. Orders already given are never cancelled by Esc.
    /// </summary>
    public static class EscRouter
    {
        public static EscTarget Route(EscState s)
        {
            if (s.Page != SystemPage.Closed)
            {
                if (s.Confirm)
                { return EscTarget.PanelConfirm; }
                return s.Page == SystemPage.Main ? EscTarget.PanelClose : EscTarget.PanelBack;
            }
            if (s.Confirm)
            { return EscTarget.Confirm; }
            if (s.MainMenu)
            { return EscTarget.None; }
            if (s.TextField)
            { return EscTarget.TextField; }
            if (s.Drag)
            { return EscTarget.Drag; }
            if (s.Transient)
            { return EscTarget.Transient; }
            if (s.ToolStep)
            { return EscTarget.ToolStep; }
            if (s.ToolMode)
            { return EscTarget.ToolMode; }
            if (s.Sheet)
            { return EscTarget.Sheet; }
            return EscTarget.OpenPanel;
        }
    }

    /// <summary>Who gets input while a screen is up.</summary>
    public static class InputGate
    {
        /// <summary>Walking, jumping, tool and sheet keys, world clicks, the camera by hand: off behind any of these.</summary>
        public static bool GameInputBlocked(bool mainMenu, bool systemPanel, bool confirm, bool textField)
        {
            return mainMenu || systemPanel || confirm || textField;
        }

        /// <summary>The main screen freezes the mine; the system panel does not (D11 P4).</summary>
        public static bool SimulationRuns(bool paused, bool mainMenu, bool systemPanel)
        {
            return !paused && !mainMenu;
        }

        /// <summary>P works behind the system panel (as it did behind the old settings sheet), not behind the main screen or a question.</summary>
        public static bool PauseKeyTaken(bool mainMenu, bool confirm, bool textField)
        {
            return !mainMenu && !confirm && !textField;
        }
    }
}
