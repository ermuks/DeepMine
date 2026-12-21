using System.Collections;
using System.Globalization;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace DeepMine.Tests
{
    public sealed class EconomyClarityPlayTests
    {
        private static void Choose(string name)
        {
            var button=GameObject.Find(name).GetComponent<Button>();
            Assert.IsTrue(button.IsInteractable(),name);
            button.onClick.Invoke();
            Canvas.ForceUpdateCanvases();
        }

        [UnityTest]
        public IEnumerator DepotShowsExclusiveOddsAndLabelsEveryMaterialWithoutSpending()
        {
            bool previous=GameBootstrap.TestMode;
            GameBootstrap.TestMode=true;
            try
            {
                SceneManager.LoadScene("Assets/DeepMinePrototype/Scenes/Main.unity");
                for(int i=0;i<24;i++) yield return null;
                var host=GameBootstrap.Instance;
                Assert.AreNotEqual(Path.GetFullPath(SaveSystem.DefaultDirectory),Path.GetFullPath(GameBootstrap.ActiveSaveDir));
                Assert.IsFalse(host.AutosaveEnabled);
                host.CloseMainMenu();
                host.EndTutorial();
                host.SetLanguage(Language.Korean);
                if(host.IsPaused) host.TogglePause();
                var w=host.World;
                var front=host.Hud.Front;
                for(int id=0;id<SupplyCatalog.Count;id++) Assert.IsTrue(w.AddSupply(id));
                float until=Time.realtimeSinceStartup+12;
                while((!front.StageHubOpen || front.StageFading || front.StageHubRect(2)==null)
                    && Time.realtimeSinceStartup<until) yield return null;
                var balance=w.Wallet.BalanceCents;
                front.StageHubPress(2);
                yield return null;
                Assert.IsTrue(front.ResumesOpen);
                decimal total=0;
                for(int row=0;row<3;row++)
                {
                    var label=GameObject.Find("Draw chance "+row).GetComponent<Text>();
                    StringAssert.EndsWith("%",label.text);
                    decimal shown=decimal.Parse(label.text.TrimEnd('%'),CultureInfo.InvariantCulture);
                    decimal expected=row==0 ? w.DrawWorkerPercent(0) : 0;
                    for(int item=0;item<SupplyCatalog.Count;item++)
                        if(row==(SupplyCatalog.IsFood(item)?1:2))
                            expected+=(decimal)DrawCatalog.ItemPercent(w.DrawBand,item,w.DrawWorkerPercent(0));
                    Assert.AreEqual(decimal.Round(expected,2),shown,label.text);
                    total+=shown;
                }
                Assert.AreEqual(100m,total);
                Choose("Draw supplies");
                Choose("Material supplies");
                for(int id=SupplyCatalog.FoodCount;id<SupplyCatalog.Count;id++)
                {
                    Choose("Supply "+id);
                    var strip=GameObject.Find("Supply "+id+"/Parts per item");
                    var amounts=strip.GetComponentsInChildren<Text>();
                    int index=0;
                    for(int p=0;p<3;p++)
                    {
                        int amount=SupplyCatalog.Part(id,p);
                        if(amount==0) continue;
                        Assert.AreEqual("+"+amount,amounts[index++].text);
                    }
                    Assert.AreEqual(index,amounts.Length);
                    var labels=GameObject.Find("Supply effects").GetComponentsInChildren<Text>();
                    string expected=SupplyCatalog.Effect(id,"ko","\n");
                    Assert.IsTrue(System.Array.Exists(labels,t=>t.text==expected),expected);
                }
                Choose("Food supplies");
                Assert.IsNull(GameObject.Find("Parts per item"));
                for(int id=0;id<SupplyCatalog.Count;id++) Assert.AreEqual(1,w.SupplyCount(id));
                Assert.AreEqual(balance,w.Wallet.BalanceCents);
                Assert.Zero(w.DrawCount);
            }
            finally { GameBootstrap.TestMode=previous; }
        }
    }
}
