using System.Collections.Generic;
using UnityEngine;

namespace DeepMine
{
    // Presentation only. A separate random stream keeps people-watching from
    // changing the next expedition, recruitment rolls or the player's save.
    internal sealed class OfficeSocial
    {
        internal sealed class Visitor
        {
            public int WorkerId, Facing;
            public Vector2 Feet, Start, Goal;
            public float Distance, Travel, Duration, Pause, Beat, Conversation, Cooldown;
            public Visitor Partner;
            public int Topic;
            public bool Leads;
            public MinerExpression Mood;
            public bool Walking => Travel < Duration;
            public bool Talking => Partner != null && Conversation > 0;
            public bool Speaking => Talking && Beat >= 0 && Beat <= 1.72f;
        }

        // The speaker and the listener share one topic. The last beat is
        // left to their expressions, so the player has time to see the reply.
        private static readonly string[,] Lines =
        {
            { "빵 반쪽 먹을래?", "큰 쪽은 내 거다!", "Want half?", "I get the big half!", "パン、半分いる？", "大きいほうね！" },
            { "나 방금 졸았어?", "서서 코 골던데.", "Did I doze off?", "You snored standing up.", "今、寝てた？", "立っていびきかいてた。" },
            { "내 주먹밥이 없어…", "헬멧 안에 있잖아.", "Lost my lunch…", "Check your helmet.", "おにぎりがない…", "ヘルメットの中だよ。" },
            { "또 내 장화 신었지!", "네 건 파란색이잖아.", "Those are my boots!", "Yours are blue.", "また僕の長靴を！", "君のは青だろ。" },
            { "황금 감자 캤다!", "그냥 감자잖아.", "A golden potato!", "Just a potato.", "黄金のイモだ！", "ただのイモだよ。" },
            { "오늘은 내가 한턱낼게.", "그럼 라면에 달걀도!", "Lunch is on me.", "An extra egg, then!", "今日はおごるよ。", "じゃあ卵もつけて！" }
        };

        internal static string Line(Visitor v, Language language)
        {
            int offset=language==Language.Korean ? 0 : language==Language.Japanese ? 4 : 2;
            return Lines[v.Topic,offset+(v.Leads ? 0 : 1)];
        }

        private readonly List<Visitor> people = new List<Visitor>();
        private readonly List<Visitor> around = new List<Visitor>();
        private readonly System.Random dice;
        private const float PersonalSpace = 187f;
        private float minX, minY;
        private const float MaxX = 1560;
        private int expected;
        private bool rebuild;

        internal OfficeSocial(int seed) { dice = new System.Random(seed); }
        internal Visitor this[int i] => people[i];

        // Keep the office manager at a fixed scale even when a very wide
        // window crops part of the foreground.
        internal void Frame(float annex, float floor)
        {
            minX = -annex + 120;
            float bottom = Mathf.Clamp(floor, 19, 145);
            if (bottom>minY)
            {
                foreach(var a in around)
                {
                    a.Feet.y=Mathf.Max(bottom,a.Feet.y);
                    a.Goal.y=Mathf.Max(bottom,a.Goal.y);
                    a.Start.y=Mathf.Max(bottom,a.Start.y);
                }
            }
            minY=bottom;
        }

        private float Range(float min, float max) => Mathf.Lerp(min, max, (float)dice.NextDouble());
        private int Sign() => dice.Next(2) == 0 ? -1 : 1;
        private float FloorY(float x, float y)
        {
            // Keep the centre of the desk and the brass crew plaque usable.
            float ceiling = x < 545 ? 188 : x > 1320 ? 86 : 54;
            return Mathf.Clamp(y, minY, Mathf.Max(ceiling, minY));
        }

        internal void Seat(int i, int id)
        {
            if (i == people.Count) people.Add(new Visitor());
            if (i < expected && people[i].WorkerId != id) reordered = true;
            if (reordered || i>=expected) rebuild = true;
            people[i].WorkerId = id;
        }

        internal void SetCount(int count)
        {
            if (!rebuild && count == expected) return;
            bool adding = count > expected;
            int same = 0;
            // On recruitment, let the existing conversations continue. A
            // departure or a reordered roster invalidates the old pairings.
            if (adding && !reordered) same=expected;
            bool fresh = same == 0;
            if (fresh) around.Clear();
            for (int i=same;i<count;i++)
            {
                var a=people[i];
                a.Partner=null;
                a.Distance=a.Travel=a.Duration=a.Conversation=a.Cooldown=0;
                a.Beat=-1;
                a.Facing=Sign();
                a.Pause=Range(.3f, 3.1f);
                a.Mood=i%5==2 ? MinerExpression.Sleepy : MinerExpression.Normal;
                // The sofa and the water cooler are the first meeting spot.
                // Later hires spread into the changing room and break rooms.
                float x = i switch
                {
                    0 => 527, 1 => 309, 2 => 1430, 3 => 872, 4 => -129,
                    5 => -767,
                    _ => -1440 - (i-6)*300 + Range(-50,50)
                };
                if (i<5) x+=Range(-11,11);
                // Reserve the extent of each walk as well as the current foot.
                // A newly recruited miner cannot spawn on an occupied route.
                if (!fresh) x=FreeSpot(x);
                else if (i>=5) x = Mathf.Min(people[i-1].Feet.x-PersonalSpace,x);
                float y = i==0 ? 95 : i==1 ? 147 : Range(minY, i==3 ? 51 : 185);
                a.Feet=a.Start=a.Goal=new Vector2(x,FloorY(x,y));
                around.Add(a);
                if (!fresh) around.Sort((l,r)=>l.Feet.x.CompareTo(r.Feet.x));
            }
            if(fresh) around.Sort((a,b)=>a.Feet.x.CompareTo(b.Feet.x));
            if(count>=2 && same<2 && !people[0].Walking && people[0].Feet.x>people[1].Feet.x && people[0].Feet.x-people[1].Feet.x<285)
            {
                Pair(people[1],people[0],dice.Next(6));
                people[1].Conversation=people[0].Conversation=.24f;
                React(people[1],people[0],.24f);
            }
            if (count>=3 && same<=2) people[2].Pause=.12f;
            expected=count;
            rebuild=reordered=false;
        }

        private float FreeSpot(float ideal)
        {
            float start=minX, nearest=minX, best=float.PositiveInfinity;
            for (int i=0;i<=around.Count;i++)
            {
                var other=i==around.Count ? null : around[i];
                float end=other==null ? MaxX : Mathf.Min(other.Feet.x,other.Goal.x)-PersonalSpace;
                if (end>=start)
                {
                    float probe=Mathf.Clamp(ideal,start,end);
                    if (Mathf.Abs(probe-ideal)<best)
                    {
                        nearest=probe;
                        best=Mathf.Abs(probe-ideal);
                    }
                }
                if (other!=null) start=Mathf.Max(other.Feet.x,other.Goal.x)+PersonalSpace;
            }
            return nearest;
        }

        private bool reordered;
        private void Walk(Visitor a, float x, float y)
        {
            float dx=x-a.Feet.x;
            if(Mathf.Abs(dx)<18) return;
            a.Facing=dx>0 ? 1 : -1;
            a.Start=a.Feet;
            a.Goal=new Vector2(x,FloorY(x,y));
            a.Travel=0;
            a.Duration=Vector2.Distance(a.Start,a.Goal)/Range(124,182)+.23f;
            a.Mood=MinerExpression.Normal;
        }

        private void Advance(Visitor a,float dt)
        {
            a.Travel=Mathf.Min(a.Travel+dt,a.Duration);
            float u=a.Travel/a.Duration;
            // A short ease in and out with a constant-speed middle.
            const float ease=.16f;
            float t = u<ease ? .5f*u*u/ease : u>1-ease ?
                1-ease-.5f*(1-u)*(1-u)/ease : u-.5f*ease;
            var next=Vector2.Lerp(a.Start,a.Goal,t/(1-ease));
            a.Distance+=Vector2.Distance(a.Feet,next);
            a.Feet=next;
            if(!a.Walking) a.Pause=Range(.7f,2.1f);
        }

        private void Pair(Visitor a,Visitor b,int topic)
        {
            a.Partner=b; b.Partner=a;
            a.Leads=true; b.Leads=false;
            a.Conversation=b.Conversation=0;
            a.Topic=b.Topic=topic;
            a.Beat=b.Beat=-1;
            if(!a.Walking) a.Facing=1;
            if(!b.Walking) b.Facing=-1;
        }

        private static void React(Visitor a,Visitor b,float t)
        {
            // Each exchange has a setup, a different listener response and
            // a short closing reaction. Leave quiet time between speech marks.
            float part=t<1.94f ? t : t<3.88f ? t-1.94f : t-3.88f;
            a.Beat=t<1.94f || t>=3.88f ? part : -1;
            b.Beat=t>=1.94f && t<3.88f ? part : -1;
            if(t>=3.88f)
            {
                a.Mood=a.Topic==3 ? MinerExpression.Flustered : MinerExpression.Smile;
                b.Mood=a.Topic==2 ? MinerExpression.Proud : MinerExpression.Smile;
                return;
            }
            bool answer=t>=1.94f;
            (a.Mood,b.Mood) = a.Topic switch
            {
                1 => answer ? (MinerExpression.Surprised,MinerExpression.Flustered) :
                    (MinerExpression.Sleepy,MinerExpression.Annoyed),
                2 => answer ? (MinerExpression.Surprised,MinerExpression.Proud) :
                    (MinerExpression.Tears,MinerExpression.Flustered),
                3 => answer ? (MinerExpression.Flustered,MinerExpression.Annoyed) :
                    (MinerExpression.Angry,MinerExpression.Surprised),
                4 => answer ? (MinerExpression.Smile,MinerExpression.Tears) :
                    (MinerExpression.Proud,MinerExpression.Smile),
                _ => answer ? (MinerExpression.Proud,MinerExpression.Smile) :
                    (MinerExpression.Smile,MinerExpression.Surprised)
            };
        }
        private void Chat(Visitor a, Visitor b, float dt)
        {
            if (a.Walking || b.Walking) return;
            a.Facing=1; b.Facing=-1;
            a.Conversation+=dt;
            b.Conversation=a.Conversation;
            React(a,b,a.Conversation);
            if(a.Conversation<5.18f) return;
            a.Partner=b.Partner=null;
            a.Beat=b.Beat=-1;
            a.Pause=Range(.15f,.7f); b.Pause=Range(.5f,1.6f);
            a.Cooldown=Range(3f,6f); b.Cooldown=Range(2f,5f);
        }

        private float Lower(int i) => i==0 ? minX :
            Mathf.Max(around[i-1].Feet.x,around[i-1].Goal.x)+PersonalSpace;
        private float Upper(int i) => i+1==around.Count ? MaxX :
            Mathf.Min(around[i+1].Feet.x,around[i+1].Goal.x)-PersonalSpace;

        private bool Meet(int i, Visitor held)
        {
            if (i<0 || i+1>=around.Count) return false;
            var a=around[i]; var b=around[i+1];
            if(a==held || b==held || a.Partner!=null || b.Partner!=null ||
                a.Walking || b.Walking || a.Cooldown>0 || b.Cooldown>0) return false;
            if (b.Feet.x-a.Feet.x>960) return false;
            float left=Lower(i),right=Upper(i+1);
            if (right-left<PersonalSpace) return false;
            float spread=Mathf.Min(Range(199,246),right-left);
            float x=Mathf.Clamp((a.Feet.x+b.Feet.x-spread)*.5f+Range(-65,65),left,right-spread);
            float y=Range(69,161);
            // Either participant may arrive first or stop under the pointer.
            // Reserve both swept intervals, not only the final conversation gap.
            float stopA = Mathf.Min(x, b.Feet.x-PersonalSpace);
            float stopB = Mathf.Max(x+spread, a.Feet.x+PersonalSpace);
            Walk(a,stopA,y);
            Walk(b,stopB,y+Range(-38,38));
            Pair(a,b,dice.Next(6));
            return true;
        }

        internal void Step(float dt,int hover)
        {
            var held=hover>=0 && hover<expected ? people[hover] : null;
            for (int i=0;i<around.Count;i++)
            {
                var a=around[i];
                if(a==held) continue;
                a.Cooldown-=dt;
                if(a.Walking) Advance(a,dt);
                if(a.Partner!=null)
                {
                    if(a.Leads) Chat(a,a.Partner,dt);
                    continue;
                }
                if(a.Walking || (a.Pause-=dt)>0) continue;
                int first=dice.Next(2);
                if(a.Cooldown<=0 && dice.Next(100)<68 && (Meet(i-first,held) || Meet(i-1+first,held))) continue;
                float lo=Lower(i),hi=Upper(i);
                float x=a.Feet.x;
                float reach=Range(170,485);
                float target=Sign()==1 ? Mathf.Min(x+reach,hi) : Mathf.Max(x-reach,lo);
                if(Mathf.Abs(target-x)<85)
                    target=target>=x ? Mathf.Max(lo,x-reach) : Mathf.Min(hi,x+reach);
                if (Mathf.Abs(target-x)>40 && (a.Distance==0 || dice.Next(100)<84))
                    Walk(a,target,Range(25,184));
                else
                {
                    a.Pause=Range(1,2.5f);
                    a.Mood=dice.Next(3)==0 ? MinerExpression.Normal :
                        (dice.Next(2)==0 ? MinerExpression.Sleepy : MinerExpression.Smile);
                }
            }
        }
    }
}
