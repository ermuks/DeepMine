using UnityEngine;

namespace DeepMine
{
    public sealed partial class FrontEnd
    {
        private RectTransform workTools;

        private void BuildWorkTools()
        {
            workTools = UiKit.Rect("Field workshop", layer);
            UiKit.Place(workTools,Vector2.one,Vector2.one,Vector2.one,new Vector2(-Theme.Edge,-150),new Vector2(196,98));
            UiKit.UiButton AddKey(string name, string caption, string icon, ButtonKind kind, UnityEngine.Events.UnityAction click)
            {
                var b = UiKit.Button(workTools,UiKit.Ic(icon),caption,Theme.F18,kind,click);
                b.Rt.name = name;
                MineArt.ShiftButton(b);
                return b;
            }
            var join = AddKey("Join field",JoinFieldText(),"pickaxe",ButtonKind.Light,() => host.JoinDispatch());
            var bench = AddKey("Field workshop button",ColonyText("공방","Workshop","工房"),"upgrade",ButtonKind.Secondary,OpenWorkshop);
            UiKit.TopLeft(join.Rt,0,0,196,46);
            UiKit.TopLeft(bench.Rt,0,52,196,46);
        }

        private void TickDispatch(bool visible, float dt)
        {
            bool show = visible && w.DispatchOnly && !w.ReturningToPost && !StagePageOpen && !ColonyMapOpen && !stageBusy;
            if (show && workTools == null) BuildWorkTools();
            if (workTools != null && workTools.gameObject.activeSelf != show) workTools.gameObject.SetActive(show);
        }
    }
}
