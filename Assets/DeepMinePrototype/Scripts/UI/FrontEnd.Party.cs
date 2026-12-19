using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    public sealed partial class FrontEnd
    {
        // Keep the same place in the list when a worker walks, sells or rests.
        // Only the visible page gets portraits, text updates and gauges.
        private const int PartyPageSize = 5;
        private const float PartyWidth = 340, PartyTop = 50, PartyPitch = 76;
        private sealed class PartyMember
        {
            public RectTransform Root;
            public MinerPortrait Portrait;
            public Text Name, State, Stamina, Load;
            public UiKit.Bar Energy, Weight;
            public WorkerAgent Worker;
            public int Status = -1, Grade = -1;
            public float Value = -1, Limit = -1;
            public long Grams = -1, Capacity = -1;
        }

        private readonly List<WorkerAgent> party = new List<WorkerAgent>();
        private readonly PartyMember[] partyRows = new PartyMember[PartyPageSize];
        private RectTransform partyRoot;
        internal RectTransform VisibleParty => partyRoot != null && partyRoot.gameObject.activeInHierarchy ? partyRoot : null;
        private UiKit.UiButton partyToggle, partyBack, partyNext;
        private Text partyCount, partyPageNumber;
        private Image partyChevron;
        private bool partyFolded;
        private int partyPage, shownPartyPage = -1, shownPartyCount = -1;
        private float partyPoll;

        private void BuildParty()
        {
            partyRoot = UiKit.Rect("Favorite party", layer);
            UiKit.OwnCanvas(partyRoot, true);
            UiKit.TopLeft(partyRoot, Theme.Edge, Theme.Edge + HudController.ToolbarHeight + 12, PartyWidth, PartyTop);
            MineArt.ShiftPlate(partyRoot).raycastTarget = true;
            partyToggle = UiKit.Blank(partyRoot, ButtonKind.Secondary, () =>
            {
                partyFolded = !partyFolded;
                shownPartyPage = -1;
                RefreshParty();
            });
            partyToggle.Rt.name = "Party toggle";
            MineArt.ShiftButton(partyToggle);
            var star = UiKit.Rect("Favorite star", partyToggle.Rt).gameObject.AddComponent<WorkerStar>();
            star.raycastTarget = false;
            star.color = UiKit.ActionInk;
            UiKit.TopLeft(star.rectTransform, 8, 6, 30, 30);
            partyCount = StaffLine(partyToggle.Rt, "", Theme.F18, UiKit.ActionInk, TextAnchor.MiddleLeft, 42, 0, 106, 42);
            partyCount.name = "Party title";
            partyChevron = UiKit.Icon(partyToggle.Rt, UiKit.Ic("chevron_down"), 16, Color.white);
            partyChevron.canvasRenderer.SetColor(UiKit.ActionInk);
            UiKit.Place(partyChevron.rectTransform, Vector2.right, Vector2.one, new Vector2(1,.5f),
                new Vector2(-9,0), new Vector2(16,-26));
            partyBack = UiKit.IconButton(partyRoot, UiKit.Ic("chevron_right"), 42, 20, ButtonKind.Secondary, () => TurnParty(-1));
            partyBack.Rt.name = "Party previous";
            MineArt.ShiftButton(partyBack);
            partyBack.Icon.rectTransform.localScale = new Vector3(-1, 1, 1);
            UiKit.TopLeft(partyBack.Rt, PartyWidth - 152, 4, 42, 42);
            partyNext = UiKit.IconButton(partyRoot, UiKit.Ic("chevron_right"), 42, 20, ButtonKind.Secondary, () => TurnParty(1));
            partyNext.Rt.name = "Party next";
            MineArt.ShiftButton(partyNext);
            UiKit.TopLeft(partyNext.Rt, PartyWidth - 46, 4, 42, 42);
            partyPageNumber = StaffLine(partyRoot, "", Theme.F15, Theme.Mid, TextAnchor.MiddleCenter, PartyWidth-110, 4, 64, 42);
        }

        private void TurnParty(int delta)
        {
            partyPage += delta;
            RefreshParty();
        }

        // Keep both localised text and three-digit counts clear of the arrows.
        // Choose an authored font size rather than scaling pixel glyphs.
        private static void SetPartyHeading(Text label, string text)
        {
            label.text = text;
            label.font = MineArt.Typeface(Theme.F18);
            label.fontSize = Theme.F18;
            if (label.preferredWidth > label.rectTransform.rect.width)
            {
                label.font = MineArt.Typeface(Theme.F15);
                label.fontSize = Theme.F15;
            }
        }

        private PartyMember NewPartyRow(int index)
        {
            var row = new PartyMember();
            row.Root = UiKit.Flat("Party member " + (index+1), partyRoot, MineArt.Paint(0x1e1526)).rectTransform;
            UiKit.TopLeft(row.Root, 8, PartyTop + index * PartyPitch, PartyWidth-16, PartyPitch-4);
            row.Portrait = MinerPortrait.Place(row.Root, 1, Vector2.zero, new Vector2(31, 9), 1, 54);
            row.Name = StaffLine(row.Root, "", Theme.F18, Theme.Bone, TextAnchor.MiddleLeft, 62, 1, 146, 26);
            row.State = StaffLine(row.Root, "", Theme.F15, Theme.Mid, TextAnchor.MiddleRight, 212, 1, 102, 26);
            row.State.name = "Party status";
            row.Name.name = "Party name";
            UiKit.TopLeft(UiKit.Icon(row.Root, UiKit.Ic(w.ContinuousMining ? "pickaxe" : "heart"), 16, Color.white).rectTransform, 62, 29, 16, 16);
            UiKit.TopLeft(UiKit.Icon(row.Root, UiKit.Ic("backpack"), 16, Color.white).rectTransform, 62, 51, 16, 16);
            row.Energy = UiKit.MakeBar(row.Root, Theme.Positive);
            row.Weight = UiKit.MakeBar(row.Root, Theme.Amber);
            MineArt.ShiftGauge(row.Energy);
            MineArt.ShiftGauge(row.Weight);
            row.Stamina = StaffLine(row.Root, "", Theme.F15, Theme.Bone, TextAnchor.MiddleRight, 176, 26, 138, 22);
            row.Load = StaffLine(row.Root, "", Theme.F15, Theme.Bone, TextAnchor.MiddleRight, 176, 48, 138, 22);
            row.Stamina.name = w.ContinuousMining ? "Party depth" : "Party stamina";
            row.Load.name = "Party weight";
            return row;
        }

        private string PartyActivity(int state)
        {
            if (state == (int)WorkerState.Count)
                return w.ContinuousMining ? ColonyText("회복 중", "Recovering", "回復中") : ColonyText("작업 종료", "Off duty", "作業終了");
            switch ((WorkerState)state)
            {
                case WorkerState.SearchingJob: return ColonyText("탐색 중", "Searching", "探索中");
                case WorkerState.MovingToJob: return ColonyText("이동 중", "Moving", "移動中");
                case WorkerState.ReturningToWork: return ColonyText("복귀 중", "To work", "復帰中");
                case WorkerState.ReturningToCamp: return ColonyText("운반 중", "Hauling", "運搬中");
                case WorkerState.FollowingPlayer: return ColonyText("합류 중", "Joining", "合流中");
                case WorkerState.WaitingNearPlayer: return ColonyText("집결 대기", "Waiting", "集合待ち");
                case WorkerState.Stuck: return ColonyText("경로 탐색", "Rerouting", "経路探索");
                default: return loc.T("state." + (WorkerState)state);
            }
        }

        private void ShowPartyRow(PartyMember row, WorkerAgent worker)
        {
            int grade=w.Grade(worker);
            bool changed = row.Worker != worker || row.Portrait.Stars!=worker.Stars || row.Grade!=grade;
            if (changed)
            {
                row.Worker = worker;
                row.Grade=grade;
                row.Portrait.Show(worker.Variant,worker.Stars);
                string name = worker.Name(loc.IsKorean);
                row.Name.text = name;
                if (row.Name.preferredWidth > row.Name.rectTransform.rect.width)
                {
                    var elements = new StringInfo(name);
                    for (int n = elements.LengthInTextElements - 1; n > 0; n--)
                    {
                        row.Name.text = elements.SubstringByTextElements(0, n) + "…";
                        if (row.Name.preferredWidth <= row.Name.rectTransform.rect.width) break;
                    }
                }
                UiTip.Set(row.Root.gameObject, name, null, StaffGrade(worker)+"   ·   "+CrewTraitLabel(worker.Resume));
            }
            int state = worker.StageOut ? (int)WorkerState.Count : (int)worker.State;
            if (changed || state != row.Status)
            {
                row.Status = state;
                row.State.text = PartyActivity(state);
                row.State.color = worker.StageOut ? Theme.Low :
                    worker.State == WorkerState.Stuck ? Theme.Danger :
                    worker.State == WorkerState.Mining ? Theme.Positive :
                    worker.State == WorkerState.Selling ? Theme.Amber : Theme.Info;
            }
            var bag = worker.Backpack;
            // Current depth against the deepest open face shows at a glance
            // which workers are on the front and which are hauling back.
            float value = w.ContinuousMining ? Mathf.Max(0, Mathf.Round(-(float)worker.Motor.Y * 10f) / 10f) : worker.Stamina;
            float limit = w.ContinuousMining ? Mathf.Max(.1f, Mathf.Round((float)w.StageDeepMeters * 10f) / 10f) : worker.MaxStamina;
            bool positionChanged = changed || row.Value != value || row.Limit != limit;
            bool weightChanged = row.Grams != bag.MassGrams || row.Capacity != bag.CapacityGrams;
            if (!positionChanged && !weightChanged) return;
            if (positionChanged)
            {
                row.Value = value;
                row.Limit = limit;
                row.Stamina.text = w.ContinuousMining ? UiFmt.Length(value) :
                    UiFmt.Stamina(row.Value) + " / " + UiFmt.Stamina(row.Limit);
                bool tired = !w.ContinuousMining && worker.StaminaFraction <= .1f;
                row.Stamina.color = tired ? Theme.Danger : Theme.Bone;
                row.Energy.FillImage.color = w.ContinuousMining ? Theme.Info : tired ? Theme.Danger : Theme.Positive;
                row.Energy.Set(w.ContinuousMining ? value / limit : worker.StaminaFraction);
            }
            if (weightChanged)
            {
                row.Grams = bag.MassGrams;
                row.Capacity = bag.CapacityGrams;
                row.Load.text = UiFmt.PackKilograms(row.Grams,row.Capacity) + " / " + UiFmt.PackLimit(row.Capacity);
                row.Load.color = bag.IsFull ? Theme.Amber : Theme.Bone;
                row.Weight.Set(bag.Fill01);
            }
            // Right-align all numbers and keep room for fractional or overfilled bags.
            float text = Mathf.Max(138, Mathf.Ceil(Mathf.Max(row.Stamina.preferredWidth, row.Load.preferredWidth)));
            float width = Mathf.Max(0, 222-text);
            UiKit.TopLeft(UiKit.BarRect(row.Energy), 84, 31, width, 12);
            UiKit.TopLeft(UiKit.BarRect(row.Weight), 84, 53, width, 12);
        }

        private void RefreshParty()
        {
            int pages = (party.Count + PartyPageSize - 1) / PartyPageSize;
            partyPage = Mathf.Clamp(partyPage, 0, pages - 1);
            int start = partyPage * PartyPageSize;
            int visible = partyFolded ? 0 : Mathf.Min(PartyPageSize, party.Count-start);
            if (shownPartyPage != partyPage || shownPartyCount != party.Count)
            {
                shownPartyPage = partyPage;
                shownPartyCount = party.Count;
                bool multi = !partyFolded && pages > 1;
                partyRoot.sizeDelta = new Vector2(partyFolded ? 196 : PartyWidth, PartyTop + visible * PartyPitch + (partyFolded ? 0 : 4));
                UiKit.TopLeft(partyToggle.Rt, 4, 4, multi ? 178 : partyRoot.sizeDelta.x - 8, 42);
                partyChevron.rectTransform.localScale = new Vector3(1, partyFolded ? 1 : -1, 1);
                SetPartyHeading(partyCount, ColonyText("즐겨찾기", "Favorites", "お気に入り") + " " + UiFmt.Count(party.Count));
                partyPageNumber.gameObject.SetActive(multi);
                partyBack.Rt.gameObject.SetActive(multi);
                partyNext.Rt.gameObject.SetActive(multi);
                partyBack.SetInteractable(partyPage > 0);
                partyNext.SetInteractable(partyPage+1 < pages);
                partyPageNumber.text = (partyPage + 1) + "/" + pages;
            }
            for (int i=0; i<PartyPageSize; ++i)
            {
                if (i < visible && partyRows[i] == null) partyRows[i] = NewPartyRow(i);
                var row = partyRows[i];
                if (row == null) continue;
                if (row.Root.gameObject.activeSelf != (i < visible)) row.Root.gameObject.SetActive(i < visible);
                if (i < visible) ShowPartyRow(row, party[start+i]);
                else row.Worker = null;
            }
        }

        private void TickParty(float dt)
        {
            if (!stripOn || stageBusy || Commuting || StagePageOpen || ColonyMapOpen || RelicRewardOpen)
            {
                if (partyRoot != null && partyRoot.gameObject.activeSelf)
                {
                    partyRoot.gameObject.SetActive(false);
                    // A profile can be renamed without replacing its worker.
                    foreach (PartyMember row in partyRows) if (row != null) row.Worker = null;
                }
                partyPoll = 0;
                return;
            }
            partyPoll -= dt;
            if (partyPoll > 0) return;
            partyPoll = .15f;
            party.Clear();
            foreach (var a in w.Crew.Workers)
                if (a.Favorite && !a.Dismissing && !a.Dismissed) party.Add(a);
            if (party.Count == 0)
            {
                if (partyRoot == null) return;
                if (partyRoot.gameObject.activeSelf) partyRoot.gameObject.SetActive(false);
                partyPage = 0;
                return;
            }
            if (partyRoot == null) BuildParty();
            if (!partyRoot.gameObject.activeSelf) partyRoot.gameObject.SetActive(true);
            RefreshParty();
        }
    }
}
