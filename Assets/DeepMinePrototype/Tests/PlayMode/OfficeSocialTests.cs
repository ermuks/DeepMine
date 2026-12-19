using System;
using NUnit.Framework;
using UnityEngine;

namespace DeepMine.Tests
{
    public sealed class OfficeSocialTests
    {
        private static void Populate(OfficeSocial floor,int count)
        {
            floor.Frame(OfficeActors.WingFor(count),19);
            for (int i=0;i<count;++i) floor.Seat(i,1000+i);
            floor.SetCount(count);
        }

        [TestCase(7)]
        [TestCase(23)]
        [TestCase(80)]
        [TestCase(1000)]
        public void WanderingLeavesRoomForIndividualSelection(int count)
        {
            var life=new OfficeSocial(1009);
            Populate(life,count);
            var positions=new float[count];
            var held=life[0].Feet;
            int replies=0, walks=0;
            float minSpacing=float.MaxValue, minX=float.MaxValue, maxX=float.MinValue;
            for(int step=0;step<2400;++step)
            {
                // Also interrupt many different walks on the way to meetings.
                int hover=step<100 ? 0 : step%35<17 ? ((step/35)*11)%count : -1;
                Vector2 pointed=hover>=0 ? life[hover].Feet : Vector2.zero;
                life.Step(.05f,hover);
                if(hover>=0) Assert.AreEqual(pointed,life[hover].Feet);
                if(step<100) Assert.AreEqual(held,life[0].Feet);
                if(step%5!=0) continue;
                for (int i=0;i<count;++i)
                {
                    var person=life[i];
                    positions[i]=person.Feet.x;
                    if(person.Walking) walks++;
                    if(person.Speaking && !person.Leads) replies++;
                }
                Array.Sort(positions);
                for(int j=1;j<count;++j) minSpacing=Mathf.Min(minSpacing,positions[j]-positions[j-1]);
                minX=Mathf.Min(minX,positions[0]); maxX=Mathf.Max(maxX,positions[count-1]);
            }
            Assert.Greater(walks,0);
            Assert.Greater(replies,0);
            Assert.GreaterOrEqual(minX,-OfficeActors.WingFor(count)+80);
            Assert.LessOrEqual(maxX,1600);
            Assert.GreaterOrEqual(minSpacing,184,"20 art pixels and three pixels of breathing room");
        }

        [Test]
        public void HiringDuringAWalkDoesNotMoveTheExistingWorkers()
        {
            var life=new OfficeSocial(77);
            for(int count=1;count<=25;count++)
            {
                var saved=new Vector2[count-1];
                for (int i=0;i<saved.Length;i++) saved[i]=life[i].Feet;
                Populate(life,count);
                for (int i=0;i<saved.Length;i++)
                {
                    Assert.AreEqual(saved[i],life[i].Feet);
                    Assert.GreaterOrEqual(Mathf.Abs(life[count-1].Feet.x-saved[i].x),160);
                }
                for(int tick=0;tick<76;tick++) life.Step(.05f,-1);
            }
        }
    }
}
