using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DeepMine.Tests
{
    public class ColonyPlayTests
    {
        private static void Click(Transform target)
        {
            var button = target.GetComponent<Button>();
            Assert.IsTrue(button != null && button.isActiveAndEnabled && button.IsInteractable(), target.name);
            button.onClick.Invoke();
        }

        private static IEnumerator Capture(string frame)
        {
            yield return new WaitForSecondsRealtime(.38f);
            string folder = GameBootstrap.Arg("-dmLobbyFrames");
            if (!string.IsNullOrEmpty(folder)) ViewSize.Capture(Path.Combine(folder, frame + ".png"));
            yield return null;
        }

        private static bool Campaign(GameWorld world)
        {
            string folder = Environment.GetEnvironmentVariable("DEEP_MINE_TEAM_RESULT");
            if (!string.IsNullOrEmpty(folder))
            {
                string path = Path.Combine(folder, "colony.json");
                if (File.Exists(path))
                {
                    var campaign = JsonUtility.FromJson<ColonySave>(File.ReadAllText(path));
                    world.RestoreColony(campaign);
                    Assert.Greater(world.ColonyRoadCount, 0);
                    CollectionAssert.AreEqual(campaign.trails, world.CaptureColony().trails);
                    CollectionAssert.AreEqual(campaign.depots, world.CaptureColony().depots);
                    int hauls = 0;
                    for (int i = 2; i < campaign.depots.Length; i += 3) hauls += campaign.depots[i];
                    Assert.AreEqual(hauls, world.ColonyHauls);
                    Assert.AreEqual(campaign.meters, world.ColonyMeters);
                    return true;
                }
            }
            // Standalone UI fixture. It exercises label spacing without making
            // up tunnel geometry in the absence of a full campaign recording.
            world.RestoreColony(null);
            for (int i = 0; i < world.FinalStageNumber; i++)
            {
                var sale = i == 0 ? world.Facilities.HQ :
                    world.Facilities.Add(FacilityKind.Outpost, 5.4, -world.StageDepthOf(i), 1, 0, 0);
                world.OnColonySale(world.Player, new SaleReceipt { CellsSold = 1 }, sale);
            }
            return false;
        }

        [UnityTest]
        public IEnumerator MapShowsPlayerExcavationAndSalesAtFourteenPosts()
        {
            bool previous = GameBootstrap.TestMode;
            GameBootstrap.TestMode = true;
            try
            {
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for (int i = 0; i < 24; i++) yield return null;
                var host = GameBootstrap.Instance;
                var w = host.World;
                var front = host.Hud.Front;
                host.CloseMainMenu();
                if (host.IsPaused) host.TogglePause();
                if (w.StagePhase == StagePhase.Hub) w.StartStage();
                yield return new WaitForSecondsRealtime(.9f);
                Assert.IsNotNull(front.ColonyButtonRect);
                var labelText = front.ColonyButtonRect.GetComponentInChildren<Text>();
                var loc = w.Defs.Loc;
                Assert.AreEqual(loc.IsKorean ? "갱도 지도" : loc.Current == Language.Japanese ? "坑道地図" : "Mine map",
                    labelText.text.Replace('\u00a0', ' '));
                Assert.LessOrEqual(labelText.preferredWidth, labelText.rectTransform.rect.width + 1, labelText.text);
                int zoom = host.CameraCtl.ZoomIndex;
                Click(front.ColonyButtonRect);
                double before = w.Clock.SimTime;
                var p = w.Player;
                long x = DMath.CellOfMeters(p.Motor.X + .45);
                p.BeginSwing(w, x, -1);
                p.UpdateSwing(w, p.SwingDuration);
                Assert.Greater(w.ColonyTileCount, 0);
                Assert.IsFalse(w.Terrain.IsSolid(x, -1));
                yield return Capture("colony-excavation");
                Assert.IsTrue(front.ColonyMapOpen);
                Assert.IsFalse(host.IsPaused);
                Assert.Greater(w.Clock.SimTime, before);
                var plot = front.ColonyChartRect;
                var map = plot.GetComponentInChildren<RawImage>();
                Assert.IsNotNull(map.texture);
                Assert.Greater(map.texture.width, 200);
                Assert.IsTrue(plot.Find("Last strike").gameObject.activeInHierarchy);
                Assert.AreEqual(zoom, host.CameraCtl.ZoomIndex);
                Click(plot.parent.Find("Colony_minus"));
                yield return null;
                Click(front.ColonyButtonRect);
                Click(front.ColonyButtonRect);
                host.TogglePause();
                long removed = w.Terrain.TotalCellsRemoved;
                var original = w.CaptureColony();
                long originalDepth = w.StageDeepCellY;
                int stage = w.StageNumber, unlocked = w.StageUnlocked;
                bool actual = Campaign(w);
                // Campaign data only contains the routes, not the player pose.
                // Keep the game camera on the test miner but put the goal strip
                // in the recorded mine's final band instead of stage one.
                w.StageNumber = w.StageUnlocked = w.FinalStageNumber;
                w.StageDeepCellY = -(long)Math.Round(w.StageGoalDepth * WorldConstants.CellsPerMeter);
                Assert.AreEqual(1000d, w.StageDeepMeters);
                Assert.AreEqual(14, w.ColonyStationCount);
                Click(plot.parent.Find("Colony_fit"));
                yield return Capture(actual ? "colony-campaign-traffic" : "colony-depot-layout");
                if (!actual)
                {
                    // Here the survey prompt and an outpost share the same screen column.
                    var survey = GameObject.Find("Rock detail");
                    Assert.IsNotNull(survey);
                    var corners = new Vector3[4];
                    Rect Box(RectTransform rt)
                    {
                        rt.GetWorldCorners(corners);
                        return Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
                    }
                    var hint = Box((RectTransform)survey.transform);
                    int compared = 0;
                    foreach (var text in survey.transform.parent.parent.GetComponentsInChildren<Text>())
                    {
                        if (text.text != loc.T("facility.Outpost")) continue;
                        var bounds = Box(text.rectTransform);
                        var stack = Box((RectTransform)text.GetComponentInParent<CanvasGroup>().transform);
                        Assert.IsFalse(hint.Overlaps(bounds), "Survey covers the sale point name");
                        Assert.IsFalse(hint.Overlaps(stack), "Survey covers the sale point marker");
                        ++compared;
                    }
                    Assert.Greater(compared, 0);
                }
                Assert.IsNull(GameObject.Find("Colony roads"));
                Assert.IsNull(GameObject.Find("NestRoom"));
                float lastY = float.MaxValue;
                for (int i = 0; i < 14; ++i)
                {
                    var label = plot.Find("Depot " + i).GetComponent<Text>();
                    Assert.IsTrue(label.isActiveAndEnabled);
                    Assert.IsTrue(label.text.Contains("m"));
                    Assert.LessOrEqual(label.preferredWidth, label.rectTransform.rect.width + 1, label.text);
                    Assert.LessOrEqual(label.rectTransform.anchoredPosition.y + 24, lastY, label.text);
                    lastY = label.rectTransform.anchoredPosition.y;
                }
                Click(plot.parent.Find("Colony_plus"));
                yield return null;
                Assert.IsFalse(plot.Find("Depot 0").gameObject.activeInHierarchy);
                Click(plot.parent.Find("Colony_crew"));
                yield return null;
                Assert.AreEqual(removed, w.Terrain.TotalCellsRemoved, "Inspecting the map cannot alter the terrain");
                Assert.IsTrue(front.StageBack());
                Assert.IsFalse(front.ColonyMapOpen);
                Assert.IsTrue(host.IsPaused, "Closing the chart leaves a user pause alone");
                w.StageNumber = stage;
                w.StageUnlocked = unlocked;
                w.StageDeepCellY = originalDepth;
                w.RestoreColony(original);
                host.TogglePause();
            }
            finally
            {
                GameBootstrap.TestMode = previous;
            }
        }
    }
}
