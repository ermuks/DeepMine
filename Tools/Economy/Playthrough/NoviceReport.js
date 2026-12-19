// Run: node NoviceReport.js outputDirectory activeTrialDirectory firstTour1 firstTour2 firstTour3
// All inputs are the simulator's own flat CSV files. Fail on a mismatched comparison.
const fs=require('node:fs'), path=require('node:path'), check=require('node:assert/strict');
const [out,active,...trips]=process.argv.slice(2);
const file=(d,n)=>path.join(d,n);
const read=(d,n)=>fs.readFileSync(file(d,n),'utf8').replace(/^\uFEFF/,'');
const put=(n,s)=>fs.writeFileSync(file(out,n),s,{flag:'wx'});
const rows=(d,n)=>{
  let [head,...lines]=read(d,n+'.csv').trim().split(/\r?\n/);
  let keys=head.split(',');
  return lines.map(line=>{
    let fields=line.split(','); check.equal(fields.length,keys.length);
    return Object.fromEntries(keys.map((k,i)=>[k,fields[i]!=='' && !isNaN(Number(fields[i]))?Number(fields[i]):fields[i]]));
  });
};
const sum=(r,f)=>r.reduce((s,x)=>s+(typeof f==='function'?f(x):x[f]),0);
const med=v=>{let r=v.slice().sort((a,b)=>a-b); return (r[Math.floor((r.length-1)/2)]+r[Math.floor(r.length/2)])/2};
const summary=(s)=>{
  let play=sum(s,'playSec'),boss=sum(s,x=>x.veinCents+x.playerCents),team=sum(s,'crewCents'),cash=boss+team+sum(s,'autoCents');
  return {play,visits:s.length,worker:s.at(-1).crew,hit:sum(s,'picks'),l:sum(s,'leftPicks'),r:sum(s,'rightPicks'),idle:s.filter(x=>x.reason==='idle').length,
    de:s.at(-1).goal,staffShare:100*team/cash,hand:100*boss/cash,range:[Math.min(...s.map(x=>x.speed)),Math.max(...s.map(x=>x.speed))]};
};
const checks=[], comparisons=[];
const survey=trips.map((d,i)=>{
 const z=JSON.parse(read(d,'result.json')),s=rows(d,'shifts'),q=rows(d,'decisions');
 check.equal(z.status,'passed');check.equal(z.installed,true);check.equal(z.productiveTimeout,0);
 check.equal(s.length,z.shifts);check.equal(s.at(-1).reason,'installed');check.equal(s.at(-1).depth,1000);
 let wallet=2000,stage=1,n=0,speed=1,crew=0,hatches=0;
 for (let j=0;j<s.length;j++){
  const a=s[j],office=q.filter(x=>x.shift===j+1);
  check.equal(a.stage,stage);check.equal(a.shift,++n);check.equal(a.feeCents,0);
  check.equal(a.crew,crew+a.hatches-hatches);check.equal(a.speed,speed);
  check(Math.abs(a.simSec/a.speed-a.playSec)<1e-5);
  check.equal(sum(office.filter(x=>x.action!='defer'),'cents'),a.shopCents);
  wallet+=a.playerCents+a.autoCents+a.veinCents+a.crewCents+a.heartCents-a.upkeepCents-a.shopCents;
  check.equal(wallet,a.balanceCents);check(wallet>=0);
  if(a.entered){check.equal(a.entered,stage+1);stage++;n=0;}
  speed=a.nextSpeed;crew=a.nextCrew;hatches=a.hatches;
 }
 check.equal(stage,14);check.equal(sum(s,'leftPicks'),z.leftPicks);check.equal(sum(s,'rightPicks'),z.rightPicks);
 check.equal(sum(q.filter(x=>x.action==='staff'),'levels'),z.lessons);
 check(Math.abs(sum(s,'playSec')-z.activeSeconds)<1e-6);
 check.equal(sum(q,'seconds'),z.menuSeconds+z.commuteSeconds);
 const milestone=filter=>{let row=q.find(filter); if(!row)return null;return {stage:row.stage,shift:row.shift,t:sum(s.slice(0,row.shift),'playSec')+sum(q.filter(x=>x.shift<row.shift),'seconds')}};
 const stageRows=z.stages.map(u=>{
  const r=summary(s.filter(x=>x.stage===u.stage)); check(Math.abs(u.seconds-r.play)<1e-5);
  return {stage:u.stage,...r,office:sum(q.filter(x=>x.stage===u.stage),'seconds')};
 });
 const activeDir=file(active,'ABC'[i]);
 const paired=rows(activeDir,'shifts');
 for(let j=0;j<paired.length;j++)for(let key in s[j])if(key!='elapsed')check.equal(paired[j][key],s[j][key],key);
 for(const [mode,dir] of [['active',activeDir],['passive',d]]){
  const records=rows(dir,'marginal');
  for(const base of records.filter(x=>x.choice==='hold')){
   const r=records.filter(x=>x.shift===base.shift && x.owned===base.owned);
   const map=Object.fromEntries(r.map(x=>[x.choice,x]));
   if(mode==='active'){
    for (const k of ['combined60','combined120','combinedReturn','depthM','playerHits']) check.equal(map.replay[k],base[k]);
   }
   check.equal(map.hire.costCents,base.hireCents);
   for(const x of r){
    check.equal(x.walletCents,base.walletCents);check.equal(x.fromM,base.fromM);check.equal(x.seed,z.seed);check(x.costCents<=base.walletCents);
    if(x.choice==='bundle')check(x.costCents<=base.hireCents);
    if(mode==='active')check.equal(x.netWalletCents,x.combinedReturn-base.combinedReturn-x.costCents);
   }
   if(!map.bundle)continue;
   const a=map.hire,b=map.bundle;
   comparisons.push({mode,seed:z.seed,shift:a.shift,stage:a.stage,depth:a.fromM,owned:a.owned,price:a.costCents,spent:b.costCents,levels:b.purchases,
    hire:a.netWalletCents+a.costCents,train:b.netWalletCents+b.costCents,hireNet:a.netWalletCents,trainNet:b.netWalletCents,
    diff:b.netWalletCents+b.costCents-a.netWalletCents-a.costCents,crewDiff:b.crewCents-a.crewCents,depthDiff:+(b.depthM-a.depthM).toFixed(2),
    d60:mode==='active'?b.combined60-a.combined60:b.crew60Cents-a.crew60Cents,d120:mode==='active'?b.combined120-a.combined120:b.crew120Cents-a.crew120Cents,
    one:map.mine?map.mine.netWalletCents+map.mine.costCents-a.netWalletCents-a.costCents:null,
    few:map.few?map.few.netWalletCents+map.few.costCents-a.netWalletCents-a.costCents:null,
    fewCount:map.few?.purchases??null, fewPrice:map.few?.costCents??null});
  }
 }
 checks.push({seed:z.seed,shifts:s.length,matched:paired.length,control:rows(activeDir,'marginal').filter(x=>x.choice==='hold').length});
 return {seed:z.seed,stages:stageRows,all:summary(s),middle:summary(s.filter(x=>x.stage===6||x.stage===7)),start:summary(s.filter(x=>x.stage<=2)),end:summary(s.filter(x=>x.stage>=12)),
   hires:z.hires,crew:z.workerCount,lessons:z.lessons,trained:z.trained,clicks:z.clicks,misses:z.misses,menu:z.menuSeconds,commute:z.commuteSeconds,
   relocations:z.wanderings,relics:z.relics,first:milestone(x=>x.action==='relic'),staff:milestone(x=>x.action==='staff'),blast:milestone(x=>x.detail==='Dynamite'),
   staffTypical:q.filter(x=>x.action==='staff'&&x.staff>=5&&x.staff<=8).map(x=>x.levels),cuts:s.filter(x=>x.reason==='idle').map(x=>x.depth.toFixed(2)),
   sideFinds:z.leftVeins+z.rightVeins,duration:z.activeSeconds+z.menuSeconds+z.commuteSeconds};
});
const groups=[];
for(const mode of ['active','passive']){
 for (const owned of [2,3,4,5,6,7,8,10,12,15]){
  const r=comparisons.filter(x=>x.mode===mode && x.owned===owned);
  if(!r.length)continue;
  let tally=(k)=>r.filter(x=>x[k]>0).length;
  let mid=k=>med(r.map(x=>x[k]));
  let bounds=k=>[Math.min(...r.map(x=>x[k])),Math.max(...r.map(x=>x[k]))];
  groups.push({mode,owned,n:r.length,wins:tally('diff'),betterNet:r.filter(x=>x.trainNet>x.hireNet).length,crew:tally('crewDiff'),farther:tally('depthDiff'),one:tally('one'),few:tally('few'),fewTrials:r.filter(x=>x.few!=null).length,
   sixty:tally('d60'),oneTwenty:tally('d120'),price:mid('price'),spend:mid('spent'),gain:mid('diff'),net:mid('trainNet'),repay:tally('trainNet'),hireRepay:tally('hireNet'),stages:bounds('stage'),ranges:bounds('depth'),levels:bounds('levels')});
 }
}
const csv=(name,records)=>{
 let keys=Object.keys(records[0]);put(name,[keys.join(','),...records.map(r=>keys.map(k=>Array.isArray(r[k])?r[k].join('-'):r[k]).join(','))].join('\r\n')+'\r\n');
};
fs.mkdirSync(out,{recursive:true});
csv('pairwise.csv',comparisons);
csv('stages.csv',survey.flatMap(x=>x.stages.map(s=>({seed:x.seed,...s}))));
put('analysis.json',JSON.stringify({survey,checks,groups},null,2));
const format=(x)=>{let n=Math.round(x);return (Math.floor(n/60))+'분 '+String(n%60).padStart(2,'0')+'초'};
const hours=x=>Math.floor(Math.round(x/60)/60)+'시간 '+Math.round(x/60)%60+'분';
const money=n=>(n<0?'−':'')+'$'+Math.round(Math.abs(n)/100).toLocaleString('en-US');
const span=ar=>ar[0]===ar[1]?ar[0]:ar.join('–');
const headline=(k,v,h)=>'<div class="tile"><small>'+k+'</small><strong>'+v+'</strong><div>'+h+'</div></div>';
const page=x=>'<div class="stats">'+headline('엔딩까지 추정',hours(x.duration),'채굴 '+format(x.all.play))+headline('출정',x.all.visits+'회','메뉴·출근 '+format(x.menu+x.commute))+headline('최종 인부',x.crew+'명',x.trained+'명에게 총 '+x.lessons+'단계 강화')+headline('좌우 유효 타격',x.all.l+' / '+x.all.r,'첫 유물 수령 약 '+Math.round(x.first.t/60)+'분')+'</div>'+
'<h2>어디서 반복이 길었나</h2><p>막대는 출정 중 걸린 시간입니다. 수동 수익은 본인 가방 판매와 광맥·균열 보너스가 직접 채굴, 인부, 자동 투척 합계에서 차지하는 비중입니다.</p><div class="scroll"><table><thead><tr><th>도착 깊이</th><th>출정</th><th>채굴 시간</th><th>메뉴·출근</th><th>배속</th><th>인부¹</th><th>직접 타격</th><th>수동 수익</th></tr></thead><tbody>'+
x.stages.map(s=>'<tr class="'+([6,7].includes(s.stage)?'problem':'')+'"><td>'+s.de+' m</td><td>'+s.visits+'회</td><td class="bar"><i style="width:'+s.play/17+'%"></i><span>'+format(s.play)+'</span></td><td>'+format(s.office)+'</td><td>×'+span(s.range)+'</td><td>'+s.worker+'</td><td>'+s.hit+'</td><td>'+s.hand.toFixed(1)+'%</td></tr>').join('')+
'</tbody></table></div><p>¹ 각 구간의 마지막 출정 시 인원입니다. 메뉴·출근은 해당 구간을 마친 뒤의 시간을 포함합니다.</p>'+
'<div class="callout"><b>100~300m</b>에서 '+x.middle.visits+'번 출정해 '+format(x.middle.play)+'을 썼습니다. 전체 채굴 시간의 '+(100*x.middle.play/x.all.play).toFixed(1)+'%입니다. <b>700~1,000m</b>에는 '+format(x.end.play)+'이 걸렸습니다. 이때 수동 수익 비중은 '+x.end.hand.toFixed(1)+'%였습니다.</div>'+
'<p>채굴 클릭 '+x.clicks+'회 중 명령이 생성되지 않은 클릭 '+x.misses+'회. 60게임초간 채굴·판매가 없어 자동 검사가 귀환시킨 위치는 '+x.cuts.join(' m, ')+' m입니다. 실제 길찾기 장애 여부는 이 기록으로 판단할 수 없습니다.</p>';
const table=mode=>'<div class="scroll"><table><thead><tr><th>보유 → 채용 후</th><th>채용비</th><th>강화 단계 수</th><th>강화 수입 우세</th><th>차액 중앙값</th><th>지갑 우세</th><th>깊이 우세</th><th>강화비 회수</th></tr></thead><tbody>'+
groups.filter(g=>g.mode===mode).map(g=>'<tr class="'+((g.owned===7||g.owned===8)?'plus':'')+'"><td>'+g.owned+' → '+(g.owned+1)+'</td><td>'+money(g.price)+'</td><td>'+span(g.levels)+'</td><td>'+g.wins+' / '+g.n+'</td><td>'+money(g.gain)+'</td><td>'+g.betterNet+' / '+g.n+'</td><td>'+g.farther+' / '+g.n+'</td><td>'+g.repay+' / '+g.n+'</td></tr>').join('')+
'</tbody></table></div>';
const top=groups.filter(x=>x.mode==='active'&&[7,8].includes(x.owned));
const html='<!doctype html><html lang="ko"><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><title>Deep Mine · 첫 플레이 분석</title><style>'+
'body{margin:auto;background:#101720;color:#edf3f9;font:16px/1.65 "Malgun Gothic",sans-serif;font-variant-numeric:tabular-nums;max-width:1120px;padding:38px 5% 64px;word-break:keep-all}h1,h2{line-height:1.35;letter-spacing:-.06em}h1{font-size:clamp(29px,4vw,48px);margin:14px 0}h2{font-size:25px;margin:38px 0 12px}p,li{color:#bfcdde}small,.label{color:#94e1d2;letter-spacing:.04em}.label{font:bold 14px monospace;letter-spacing:.2em}b{color:#f7c571}.stats{display:grid;grid-template-columns:repeat(auto-fit,minmax(209px,1fr));gap:12px;margin-top:18px}.tile,.callout,details{background:#1d2a38;border:1px solid #304253;padding:18px 20px;border-radius:12px}.tile div{font-size:14px;color:#becddd}strong{display:block;font-size:25px;color:#fff;margin:5px 0}button{font:inherit;color:#d4e1f1;background:#1d2a38;border:none;border-radius:8px;padding:9px 16px;margin:0 6px 6px 0;cursor:pointer}button[aria-pressed=true]{background:#f3be62;color:#151a22;font-weight:bold}button:focus-visible{outline:3px solid white}.scroll{overflow-x:auto;border-radius:10px}table{border-collapse:collapse;width:100%;white-space:nowrap;text-align:right;background:#18232e;font-size:15px}th,td{padding:10px 13px;border-bottom:1px solid #304050}th{color:#c4d2e1;background:#253446;font-size:14px}th:first-child,td:first-child{text-align:left;font-weight:bold}.problem{color:#ffce82;background:#342d29}.plus{color:#a4f1d7;background:#1b3633}.bar{width:24%;position:relative}.bar i{position:absolute;left:0;background:#41678a;top:7px;bottom:7px;border-radius:4px;opacity:.55}.problem i{background:#905824}.bar span{position:relative}summary{cursor:pointer;font-weight:bold}section{margin-top:25px}details{margin-top:24px}hr{border:none;border-top:1px solid #374758;margin:42px 0 28px}@media print{[hidden]{display:block!important}body{color:#000;background:white}button{display:none}*{print-color-adjust:exact}}'+
'</style><main><div class="label">DEEP MINE &nbsp; / &nbsp; FIRST PLAY</div><h1>첫 채굴에서 유전 설치까지</h1><p>세 가지 월드에서 좌우 탐색과 채용, 개인 강화를 섞어 진행한 행동 모델입니다. 실제 이용자 조사와 구별해 해석해야 합니다. 시드별로 월드와 입력 순서가 함께 달라집니다.</p>'+
'<section id="r">'+survey.map((x,i)=>'<button aria-pressed="'+(!i)+'">주행 '+(i+1)+' · '+x.seed+'</button>').join('')+survey.map((x,i)=>'<article '+(i?'hidden':'')+'>'+page(x)+'</article>').join('')+'</section>'+
'<hr><h2>채용비를 기존 인부에게 쓴다면</h2><p>같은 대기실을 복원하고 120게임초 뒤 귀환해 남은 짐을 정산했습니다. 채용비를 한도로 여러 명의 채굴·가방·체력·이동·등반을 순서대로 사는 경우와 한 명을 채용한 경우를 대조했습니다. 후보와 소지금은 실제 출정 중 획득한 값입니다.</p>'+
'<div class="callout"><b>7~8명 보유</b>에서 분산 강화는 수입 비교 '+sum(top,"wins")+'/'+sum(top,"n")+'회 우세했습니다. 같은 시점에 한 사람의 채굴·가방·체력을 각 한 단계까지 산 쪽은 '+sum(top,"few")+'/'+sum(top,"fewTrials")+'회였습니다. 분산 강화의 성적을 개인 한 명의 보너스로 해석하면 안 됩니다.</div>'+
'<section id="m"><button aria-pressed="true">같은 입력으로 직접 채굴</button><button aria-pressed="false">플레이어 대기</button><article>'+table('active')+'</article><article hidden>'+table('passive')+'</article></section>'+
'<p>차액은 분산 강화 수입에서 채용 수입을 뺀 값입니다. 두 선택지 모두 판매·자동 정산·유지비를 반영했습니다. 수입은 투자비 차감 전, 지갑은 투자비 차감 후입니다. 깊이는 귀환까지 더 깊이 도달한 경우만 셌습니다. 강화비 회수는 무투자보다 최종 잔액이 더 큰 횟수입니다. 비용은 중앙값을 달러 단위로 반올림했습니다.</p>'+
'<details open><summary>측정 기준과 한계</summary><ul><li>실제 게임 코드를 초당 60틱으로 진행했습니다. 배속은 직접 선택하며 판단 간격은 약 0.48~1.28초입니다. 가끔 주변을 더 살피고 좌우로 연속해서 파며 이력서는 앞쪽 최대 세 명만 봅니다.</li><li>출정 시간은 게임 시간에 선택 배속을 적용했습니다. 메뉴는 귀환당 4초, 살펴보는 화면당 2.5초, 구매 등 조작당 1.5초, 엔딩 선택 6초로 추정했습니다. 출근은 처음 두 차례 9초씩, 이후 3초씩입니다. 로딩과 실제 PC 속도 저하는 제외했습니다.</li><li>대기실에서 각 인원수별로 시드당 최대 두 번, 비용을 낼 수 있었던 경우를 비교했습니다. 같은 월드의 연속 출정은 서로 독립된 표본이 아닙니다. 1명 구간은 채용비 한도에서 강화할 수 없어 표에서 제외했습니다.</li><li>직접 채굴 조건은 무투자 분기의 월드 좌표·시점별 명령을 다른 선택지에서도 재생했습니다. 지형이 달라지므로 실제 타격 성공 수와 수입은 달라질 수 있습니다. 대기 조건에서도 해금된 자동 투척은 작동합니다.</li><li>수익은 120게임초와 짐 정산으로 한정했습니다. 평생 수익이나 장기 투자 회수율은 측정하지 않았습니다. 수동 수익 비중은 플레이어가 길을 개척해 인부 생산을 도운 간접 효과를 제외합니다.</li></ul></details></main>'+
'<script>for(const s of document.querySelectorAll("section")){const b=[...s.querySelectorAll("button")],p=[...s.querySelectorAll("article")];b.forEach((el,i)=>el.onclick=()=>{b.forEach((x,j)=>{x.setAttribute("aria-pressed",String(j===i));p[j].hidden=j!==i})})}</script></html>';
put('report.html',html);
check.equal(survey.length,3);
put('summary.json',JSON.stringify({status:'passed',total:3,failed:0,passed:3,checks},null,2));
console.log(JSON.stringify(checks));

