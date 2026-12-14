using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using NUnit.Framework;

namespace DeepMine.Tests
{
    /// <summary>Saves the player keeps: the file name carries the title, the list is newest first, deleting takes only kept saves.</summary>
    public class KeptSaveTests
    {
        [Test]
        public void NameCarriesDayCrewAndMoney()
        {
            string slot = SaveSystem.KeptSlot(new DateTime(2026, 12, 7, 14, 3, 55), 12, 79, BigInteger.Parse("42000000000"));
            Assert.AreEqual("save-20261207-140355-d12-w79-m42000000000", slot);
            SaveEntry e;
            Assert.IsTrue(SaveSystem.ParseKept(slot, out e));
            Assert.AreEqual(12, e.Day);
            Assert.AreEqual(79, e.Workers);
            Assert.AreEqual(BigInteger.Parse("42000000000"), e.Cents);
            Assert.AreEqual("20261207-140355", e.Stamp);
            Assert.IsFalse(SaveSystem.ParseKept("slot0", out e));
            Assert.IsFalse(SaveSystem.ParseKept("slot0_before_restart", out e));
            Assert.IsFalse(SaveSystem.ParseKept("save-20261207-140355-d12-w79", out e));
        }

        [Test]
        public void ListedNewestFirstAndDeletedByNameOnly()
        {
            string dir = Path.Combine(Path.GetTempPath(), "dm_kept_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string old = SaveSystem.KeptSlot(new DateTime(2026, 12, 6, 9, 0, 0), 3, 5, new BigInteger(100));
                string late = SaveSystem.KeptSlot(new DateTime(2026, 12, 7, 9, 0, 0), 4, 6, new BigInteger(200));
                File.WriteAllText(SaveSystem.SlotPath(dir, old), "{}");
                File.WriteAllText(SaveSystem.SlotPath(dir, late), "{}");
                File.WriteAllText(SaveSystem.SlotPath(dir, "slot0"), "{}");
                List<SaveEntry> list = new List<SaveEntry>();
                SaveSystem.ListKept(dir, list);
                Assert.AreEqual(2, list.Count, "the running slot is not in the list");
                Assert.AreEqual(late, list[0].Slot);
                Assert.AreEqual(old, list[1].Slot);
                Assert.IsFalse(SaveSystem.DeleteKept(dir, "slot0"), "the running slot is never deleted from here");
                Assert.IsTrue(File.Exists(SaveSystem.SlotPath(dir, "slot0")));
                Assert.IsTrue(SaveSystem.DeleteKept(dir, old));
                SaveSystem.ListKept(dir, list);
                Assert.AreEqual(1, list.Count);
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }
    }
}
