// Usage: node Tools/Economy/Playthrough/Report.js shifts.csv report.html [drill.json] [path/to/result.json ...] [--experiments orders.json hazards.json]
// Run.cs writes fixed, comma-free fields. Only the validated columns below enter the page.
'use strict';
const fs = require('node:fs');
const path = require('node:path');
const [, , input, output] = process.argv;
if (!input || !output || path.resolve(input) === path.resolve(output) || !/\.html?$/i.test(output))
    throw new Error('Use Report.js shifts.csv output.html');
function readShifts(input) {
    const lines = fs.readFileSync(input, 'utf8').replace(/^\uFEFF/, '').trim().split(/\r?\n/);
    const fields = lines.shift().split(',');
    const names = ('stage goal shift depth simSec speed playSec crew blasts playerCents autoCents crewCents ' +
        'sales crewSales feeCents skills hires shopCents balanceCents nextSpeed nextCrew range pack crewRange crewPack radius interval reason upkeepCents relics entered').split(' ');
    const survey = fields.includes('tiles') && fields.includes('samples');
    const instant = ['veinCents','veinPayouts','paidVeinCells'];
    const hasVeins = instant.some(k => fields.includes(k));
    if (hasVeins) names.push(...instant);
    const fieldSettlement = fields.includes('fieldSales');
    if (fieldSettlement) names.push('fieldSales','heartCents');
    names.push('orders','rallies','leftAims','rightAims','leftPicks','rightPicks','leftVeins','rightVeins','veinCells',
        'well0','well1','well','litres');
    if (survey) names.push('picks','tiles','stations','hauls','roads','finds','chains','collapses','relays','samples','haulMeters','cartLoads');
    const shifts = lines.map((line, index) => {
        const parts = line.split(',');
        // Older campaigns sold all hand-mined material at the post.
        const result = {veinCents:'0', veinPayouts:0, paidVeinCells:0};
        for (const key of names) {
            const value = parts[fields.indexOf(key)];
            if (key === 'reason' && /^[a-z_]+$/i.test(value || '')) result[key] = value;
            else if (key.endsWith('Cents') && /^-?\d+$/.test(value || '')) result[key] = value;
            else if (value && Number.isFinite(Number(value)) && key !== 'reason') result[key] = Number(value);
            else throw new Error('Invalid ' + key + ' on CSV line ' + (index + 2));
        }
        if (result.speed <= 0 || Math.abs(result.playSec * result.speed - result.simSec) > 0.01)
            throw new Error('Timing mismatch at CSV line ' + (index + 2));
        if (fieldSettlement && (!Number.isSafeInteger(result.fieldSales) || result.fieldSales < 0 ||
            result.fieldSales > result.sales || BigInt(result.heartCents) < 0n))
            throw new Error('Invalid field settlement at CSV line ' + (index + 2));
        if (result.leftPicks > result.leftAims || result.rightPicks > result.rightAims || (!result.orders && result.rallies))
            throw new Error('Invalid optional input at CSV line ' + (index + 2));
        if (result.veinPayouts < 0 || result.veinPayouts > result.picks || result.paidVeinCells < result.veinPayouts ||
            (!result.veinPayouts && (result.paidVeinCells || BigInt(result.veinCents))))
            throw new Error('Invalid vein payments at CSV line ' + (index + 2));
        return result;
    });
    if (!shifts.length) throw new Error('Empty shift log');
    const end=shifts.at(-1);
    const summary=path.join(path.dirname(input),'result.json');
    if (fs.existsSync(summary)) {
        const d = JSON.parse(fs.readFileSync(summary,'utf8'));
        const seconds = shifts.reduce((v,r)=>v+r.playSec,0);
        if (!Number.isFinite(d.activeSeconds) || Math.abs(seconds-d.activeSeconds)>.001)
            throw new Error('Overlapping or missing time '+input);
        const timing = ['firstAimSeconds','firstPickSeconds','firstVeinSeconds'];
        if (hasVeins) timing.push('firstPayoutSeconds');
        for (const k of timing) {
            if(!Number.isFinite(d[k]) || d[k]<-1) throw new Error('Invalid '+k);
            end[k]=d[k];
        }
        for(const k of ['leftVeins','rightVeins','veinCells'])
            if(end[k]!==d[k])throw new Error('Result and ledger disagree on '+k);
        for (const k of ['leftAims','rightAims','leftPicks','rightPicks','rallies'])
            if (shifts.reduce((n,r)=>n+r[k],0)!==d[k]) throw new Error('Invalid input total '+k);
        if (hasVeins || d.veinCents != null)
            for (const k of instant)
                if (shifts.reduce((n,r)=>n+BigInt(r[k]),0n)!==BigInt(d[k])) throw new Error('Invalid receipt total '+k);
        if (fieldSettlement && (shifts.reduce((n,r)=>n+r.fieldSales,0)!==d.fieldSales ||
            shifts.reduce((n,r)=>n+BigInt(r.heartCents),0n)!==BigInt(d.heartCents)))
            throw new Error('Field settlement and summary disagree');
    }
    return shifts;
}
const shifts=readShifts(input);
const survey=shifts[0].tiles!==undefined;
const routes=[{title:'기준 기록',log:shifts}];

// A single scale for all three cross sections. The traffic log stores
// real strike / transit positions in centimetres, not the terrain bitmap.
function mineSections() {
    const source = path.join(path.dirname(input), 'colony.json');
    if (!survey || !fs.existsSync(source)) return '';
    const {trails,depots} = JSON.parse(fs.readFileSync(source, 'utf8'));
    if (!Array.isArray(trails) || !trails.every(Number.isFinite) ||
        trails.length !== shifts.at(-1).tiles * 3 || !Array.isArray(depots) || !depots.every(Number.isFinite))
        throw new Error('Colony history does not match campaign');
    const panels = [0,450,900].map(top => {
        const points = [], icons = [];
        for (let i=0; i<trails.length; i+=3) {
            const depth = -trails[i+1]/100;
            if (depth >= top && depth < top+50)
                points.push([trails[i]/100, depth-top, trails[i+2]&65535]);
        }
        if (!points.length) return '';
        const xs = points.map(p=>p[0]).sort((a,b)=>a-b);
        const x0 = xs[Math.floor(xs.length/2)];
        const spread = xs[Math.floor(.9*(xs.length-1))] - xs[Math.floor(.1*(xs.length-1))];
        const pixels = points.sort((a,b)=>a[2]-b[2]).map(([x,y,n]) =>
            '<rect x="'+(x-x0+24.53).toFixed(2)+'" y="'+(y-.47).toFixed(2)+'" width=".94" height=".94" fill="'+
            (n>=10 ? '#ffcb71' : n>=3 ? '#5ee2c4' : '#9b8ece')+'"/>').join('');
        for (let i=0;i<depots.length;i+=3) {
            const y = -depots[i+1]/100 - top;
            if (y>=0 && y<50) icons.push('<circle fill="#fff" stroke="#10152a" stroke-width=".3" r=".92" cx="'+
                (25+depots[i]/100-x0).toFixed(2)+'" cy="'+y.toFixed(2)+'"/>');
        }
        return '<div><b>'+top+' – '+(top+50)+' m</b><svg role="img" aria-label="채굴과 운반 위치" viewBox="0 -1 50 52">'+
            pixels+icons.join('')+'</svg><small>중앙 80%의 폭 '+spread.toFixed(1)+' m</small></div>';
    }).join('');
    return '<section class="box drill"><h2>실제로 오간 길</h2><p>같은 축척으로 본 채굴·운반 위치입니다. 보라색은 작업 흔적, 민트색은 짐을 싣고 3회 이상, 노란색은 10회 이상 통과한 칸입니다. 흰 점은 판매 거점입니다.</p><div class="cross-sections">'+
        panels+'</div><p>각 단면은 기록한 가로 좌표의 중앙값에서 좌우 25 m입니다. 폭은 해당 깊이에서 기록한 가로 좌표의 90백분위와 10백분위 차이입니다. 굴착한 전체 면적이나 터널 수와는 다릅니다.</p></section>';
}

function duration(n) {
    const t = Math.round(n);
    const pad=v=>String(v).padStart(2,'0');
    return (t>=3600? Math.floor(t/3600)+':' : '') + pad(Math.floor(t/60)%60)+':'+pad(t%60);
}
function variant(d) {
    return (d.explore ? '탐사' : '직하') + (d.orders ? '' : ' · 지시 없음') + (d.collect ? '' : ' · 유물 미회수');
}
function comparePaths(files) {
    if (!files.length) return '';
    const groups = new Map();
    const draw = cells => '<tr>'+cells.map(x=>'<td>'+x+'</td>').join('')+'</tr>';
    for (const filename of files) {
        const d = JSON.parse(fs.readFileSync(filename, 'utf8'));
        if (!d.installed || d.status !== 'passed' || d.feeStages !== 0 ||
            !['seed','activeSeconds','chains','finds','relics','samples','shifts','speed','hires','leftPicks','rightPicks','leftVeins','rightVeins','veinCells','rallies'].every(k=>Number.isFinite(d[k])))
            throw new Error('Invalid campaign comparison '+filename);
        if (!groups.has(d.seed)) groups.set(d.seed,new Map());
        const set=groups.get(d.seed), mode=variant(d);
        if (set.has(mode)) throw new Error('Duplicate play style '+mode+' for '+d.seed);
        const csv=path.join(path.dirname(filename),'shifts.csv');
        const title=d.seed+'  ·  '+mode;
        const first=path.resolve(csv)===path.resolve(input);
        if(first || fs.existsSync(csv)) {
            const log=first?shifts:readShifts(csv);
            const seconds=log.reduce((t,r)=>t+r.playSec,0);
            if(Math.abs(seconds-d.activeSeconds)>.001 || log.at(-1).reason!=='installed')
                throw new Error('Result and timeline disagree '+filename);
            if(first)routes[0].title=title;
            else routes.push({title,log});
        }
        set.set(mode,d);
    }
    let rows='';
    for (const [seed,group] of groups) {
        for (const [mode,d] of group)
            rows+=draw([seed,mode,duration(d.activeSeconds),d.shifts,d.relics+' / 20',d.samples+' / 5',d.speed+'×',
                d.leftPicks,d.rightPicks,d.leftVeins,d.rightVeins,d.veinCells,d.rallies]);
    }
    return '<section class="box drill" id="paths"><h2>같은 지형에서 길을 바꾸면</h2>'+
        '<p>같은 시드의 각 경로는 같은 지형과 유물 배치에서 시작했습니다. 모두 배속을 먼저 사고 고용과 자동 투척을 사용합니다. 탐사는 근처 단서를 따라가며 직하는 내려가는 길에 만난 보상만 얻습니다.</p>'+
        '<div class="hscroll"><table><thead><tr><th>시드</th><th>전략</th><th>전체</th><th>출정</th><th>유물</th><th>시료</th><th>배속</th><th>왼쪽 타격</th><th>오른쪽 타격</th><th>왼쪽 광맥</th><th>오른쪽 광맥</th><th>광맥 칸</th><th>집결</th></tr></thead><tbody>'+
        rows+'</tbody></table></div></section>';
}

function reviewPanel() {
    if (!survey) return '';
    const sum=(rows,key)=>rows.reduce((acc,r)=>acc+r[key],0);
    const ending=shifts.filter(r=>r.stage>11);
    const incomeRows=[[1,5],[6,10],[11,14]].map(([min,max])=>{
        const band=shifts.filter(r=>r.stage>=min&&r.stage<=max);
        if(!band.length)return '';
        const cents=['playerCents','veinCents','autoCents','crewCents'].map(k=>band.reduce((v,r)=>v+BigInt(r[k]),0n));
        const gross=cents.reduce((x,y)=>x+y,0n);
        const share=c=>gross?(Number(c)*100/Number(gross)).toFixed(1)+'%':'—';
        const cells=[min+' ~ '+max,duration(sum(band,'playSec')),sum(band,'leftPicks')+sum(band,'rightPicks'),
            sum(band,'picks'),sum(band,'blasts'),...cents.map(share)];
        return '<tr>'+cells.map(v=>'<td>'+v+'</td>').join('')+'</tr>';
    }).join('');
    const endTime=duration(sum(ending,'playSec'));
    const idle=shifts.filter(r=>r.reason==='idle').length;
    return `<section class="box drill" id="review">
<h2>더 깊이 내려갈수록 달라지는 일</h2>
<p>새 게임부터 송유관 설치까지 배속을 적용한 채굴 시간을 기록했습니다. 마지막 300 m에 걸린 시간은 ${endTime}입니다. 좌우 탐사 타격은 직접 타격에 포함됩니다.</p>
<div class="hscroll"><table><thead><tr><th>스테이지</th><th>진행 시간</th><th>좌우 탐사 타격</th><th>플레이어 타격</th><th>투척</th><th>배낭 비중</th><th>광맥·균열 비중</th><th>투척 비중</th><th>인부 비중</th></tr></thead><tbody>${incomeRows}</tbody></table></div>
<p><b>주도권의 변화</b>　비중은 각 구간에서 실제 판매한 재료의 출처를 기준으로 계산했습니다. 가격이 높은 후반 광석이 전체 평균을 크게 바꾸므로 구간을 나눴습니다. 탐사로 동료의 길을 열어 준 효과는 직접 판매액으로 잡히지 않습니다. 후반부에 타격을 많이 해도 수입 대부분이 인부에게서 나온다면 직접 파는 보람이 약하다고 느낄 수 있습니다.</p>
<p><b>반복 위험</b>　진행 정체 또는 회차 한도로 조기 종료한 출정은 ${idle}회입니다. 이 시간도 집계했습니다. 자동 플레이로는 어떤 흔적을 보고 호기심이 생겼는지, 더 파 보고 싶은 순간이 있었는지 알 수 없습니다.</p>
</section>
<section class="box drill" id="evidence"><h2>설계 근거와 한계</h2>
<p><a href="https://research.monash.edu/en/publications/playing-to-wait-a-taxonomy-of-idle-games/">Alharthi 외 · CHI 2018</a>는 방치형 게임 66종에서 직접 수행과 계획의 관계를 분석했습니다. 이 게임에서는 목표를 바꾸거나 운반에 집중할 수 있게 했습니다. 분류 연구로 특정 진행 시간이 적정하다고 단정할 수는 없습니다.</p>
<p><a href="https://www.nature.com/articles/s41562-023-01661-2">Brändle 외 · Nature Human Behaviour</a>는 29,493명의 조합 게임 기록으로 앞으로 가능한 행동과 탐색의 관계를 봤습니다. 여기서는 광맥을 따라가며 새로 보이는 지형과 그 방향을 탐사한 횟수를 구분합니다. 이 해석이 채굴 게임에서도 같은 효과를 내는지는 별도 검증이 필요합니다.</p>
<p><a href="https://doi.org/10.1145/3613904.3642656">CHI 2024 · 조작 피드백 실험</a>은 1,699명이 참여한 액션 RPG 실험으로 행동과 결과를 알아볼 수 있는 피드백의 중요성을 다룹니다. 직접 파기 전에 영향받는 칸을 보여 주고, 작업 후에는 실제 통과한 길에 흔적을 남기도록 했습니다.</p>
<p><a href="https://pubmed.ncbi.nlm.nih.gov/15517133/">Buhl 외 · 개미 굴착망 실험</a>은 집단 크기에 따른 길과 교차점 변화를 관찰했습니다. 여기서는 인부가 실제로 오간 길과 갱도의 가로 폭을 기록합니다. 생태학 논문은 재미에 대한 근거로 쓰지 않았습니다.</p>
<p><a href="https://media.gdcvault.com/gdc2015/presentations/Pecorella_Anthony_Idle_Games_The.pdf#page=34">Pecorella · GDC 2015</a>의 비용과 성장 곡선 분석에 비춰, 스테이지별 시간, 배속과 인원 변화, 수입원 비중을 함께 기록했습니다. <a href="https://www.reddit.com/r/incremental_games/comments/1kt4ins/">장르 이용자 토론</a>에서 언급된 강제 대기와 조작권 상실은 반례로 삼았습니다. 자발적으로 작성한 댓글을 전체 이용자 의견으로 일반화할 수 없습니다.</p>
</section>`;
}

function drillPanel(file) {
    if (!file) return '';
    const d = JSON.parse(fs.readFileSync(file, 'utf8'));
    if (d.status !== 'passed' || !Number.isSafeInteger(d.crew) || !Number.isSafeInteger(d.speed) ||
        d.speed < 1 || d.crew < 1 || d.ticks.length !== 4 || !d.ticks.every(t => Number.isSafeInteger(t) && t > 0))
        throw new Error('Invalid crew drill result');
    const measured = d.ticks.map((t, i) =>
        '<div><small>' + (600 + i*100) + ' → ' + (700 + i*100).toLocaleString('ko-KR') +
        ' m</small><b>' + (t / 60 / d.speed).toFixed(2) + '초</b></div>').join('');
    return '<section class="box drill"><h2>최대 강화 인부만으로 100 m를 파는 시간</h2>' +
        '<p>구매 가능한 장비를 끝까지 강화한 인부 ' + d.crew + '명을 각 구간에 따로 배치해 ' +
        d.speed + '배속으로 환산했습니다. 플레이어 채굴, 유물, 자동 투척, 해금비를 제외한 별도 실험입니다.</p>' +
        '<div class="data">' + measured + '</div></section>';
}

function show(log) {
    const $ = id => document.getElementById(id);
    const sources = ['playerCents','veinCents','autoCents','crewCents'];
    const colors = ['#ffcb71','#88ceff','#b8a5ff','#5ee2c4'];
    const labels = ['플레이어 배낭','광맥·균열','자동 투척','인부'];
    const sum = (rows, key) => rows.reduce((a,r) => a + r[key], 0);
    const money = (rows, key) => rows.reduce((a,r) => a + BigInt(r[key]), 0n);
    const fmt = n => n.toLocaleString('ko-KR');
    const cash = cents => {
        const n = BigInt(cents), p = n < 0n ? -n : n;
        const decimals = p % 100n;
        return (n < 0n ? '−' : '') + '$' + fmt(p/100n) + (decimals ? '.' + String(decimals).padStart(2,'0') : '');
    };
    const compact = n => {
        const dollars = Number(n) / 100;
        const s = Math.abs(dollars);
        const exponent = Math.min(5, Math.floor(Math.log10(Math.max(1,s)) / 3));
        if (exponent < 1) return cash(n);
        const digits = dollars / 1000**exponent;
        return '$' + Number(digits.toFixed(2)) + ['', 'K','M','B','T','Q'][exponent];
    };
    const clock = seconds => {
        const n = Math.round(seconds);
        const pad = x => String(x).padStart(2,'0');
        return (n >= 3600 ? Math.floor(n / 3600) + ':' : '') + pad(Math.floor(n / 60) % 60) + ':' + pad(n % 60);
    };
    const change = (a,b,unit='') => a === b ? a + unit : a + ' → ' + b + unit;
    const pct = (n,total) => total ? (Number(n)/Number(total)*100).toFixed(1) + '%' : '0%';
    const ending = log.at(-1).reason === 'installed';
    const menuCount = log.length - 1;
    const idle = log.filter(r => r.reason === 'idle').length;
    const active = sum(log, 'playSec');
    const sim = sum(log, 'simSec');
    const stages = [];
    for (const r of log) {
        if (stages.at(-1)?.id !== r.stage) stages.push({id:r.stage, rows:[], first:r, goal:r.goal});
        const s = stages.at(-1);
        s.rows.push(r);
        s.last = r;
    }
    for (const s of stages) {
        s.lateral = sum(s.rows, 'leftPicks') + sum(s.rows, 'rightPicks');
        s.play = sum(s.rows, 'playSec');
        s.sim = sum(s.rows, 'simSec');
        s.stops = s.rows.filter(r => r.reason === 'idle').length;
        s.menus = s.rows.length - (s === stages.at(-1) ? 1 : 0);
        s.sources = sources.map(k => money(s.rows,k));
        s.income = s.sources.reduce((a,b)=>a+b);
        s.hires = sum(s.rows,'hires');
        s.count = sum(s.rows,'blasts');
        const firstGoal = s.rows.findIndex(r => r.depth >= r.goal - 1e-6);
        s.extraTrips = firstGoal < 0 ? [] : s.rows.slice(firstGoal + 1);
    }
    function mix(values) {
        const total = values.reduce((a,b)=>a+b);
        return '<div class="meter" aria-hidden="true">' + values.map((v,i) =>
            '<i style="background:' + colors[i] + ';width:' + pct(v,total) + '"></i>').join('') +
            '</div><div class="split">' + labels.map((label,i) =>
                '<div title="' + cash(values[i]) + '"><span style="color:' + colors[i] + '">' + label + ' ' +
                pct(values[i],total) + '</span><b>' + compact(values[i]) + '</b></div>').join('') + '</div>';
    }

    let selected = stages.reduce((a,b) => a.play >= b.play ? a : b);
    let cumulative = false, zoom = 1, byTime = false;
    $('finish').textContent = ending ? fmt(stages.at(-1).goal) + ' m  ·  송유관 설치 완료' : '진행 중  ·  ' + fmt(log.at(-1).depth) + ' m';
    $('active').textContent = clock(active);
    $('sim').textContent = clock(sim);
    $('shifts').textContent = fmt(log.length) + '회';
    $('crew').textContent = log.at(-1).nextCrew + '명';
    $('blasts').textContent = fmt(sum(log,'blasts')) + '회';
    $('auto').textContent = '유료 고용 ' + sum(log,'hires') + '명';
    $('idle').textContent = '정체 종료 ' + idle + '회';
    $('reason').textContent = '채굴이나 판매가 멈추거나 회차 시간 한도를 넘겨 시뮬레이터가 조기 종료한 회차는 ' +
        idle + '회입니다. 종료 전까지 흐른 시간과 실제 판매 수입을 합계에 포함했습니다.';
    $('ending').textContent = ending ? '송유관 설치 연출은 시간 합계에서 제외했습니다.' : '송유관 설치 전까지 수집된 기록입니다.';
    $('gross').textContent = compact(sources.reduce((v,k) => v + money(log,k),0n));
    $('totalMix').innerHTML = mix(sources.map(k => money(log,k)));
    const end=log.at(-1);
    const moment=n=>n==null||n<0?'—':clock(n);
    const metrics=[
        ['첫 좌우 조준',moment(end.firstAimSeconds)],['첫 좌우 타격',moment(end.firstPickSeconds)],
        ['첫 옆 광맥 발견',moment(end.firstVeinSeconds)],['700 m 이후',clock(sum(log.filter(r=>r.stage>11),'playSec'))],
        ['왼쪽 조준 · 타격',fmt(sum(log,'leftAims'))+' · '+fmt(sum(log,'leftPicks'))],
        ['오른쪽 조준 · 타격',fmt(sum(log,'rightAims'))+' · '+fmt(sum(log,'rightPicks'))],
        ['발견한 광맥 · 좌우',fmt(end.leftVeins)+' · '+fmt(end.rightVeins)],
        ['옆 광맥 칸',fmt(end.veinCells)],
        ['첫 광맥·균열 정산',moment(end.firstPayoutSeconds)],
        ['광맥·균열 정산 횟수',fmt(sum(log,'veinPayouts'))+'회'],
        ['광맥·균열 정산 칸',fmt(sum(log,'paidVeinCells'))],
        ['광맥·균열 수입',compact(money(log,'veinCents'))]
    ];
    $('exploreGrid').innerHTML=metrics.map(([title,v])=>'<div><small>'+title+'</small><b>'+v+'</b></div>').join('');
    $('exploreHeading').textContent='플레이어의 좌우 탐사   ·   인부 집결 '+sum(log,'rallies')+'회';
    $('wellChoice').textContent=ending ? '유전 시료 '+end.samples+'/5   ·   대량 채취 '+fmt(end.well0)+' L   ·   고압 분출 '+fmt(end.well1)+' L   ·   선택한 방식은 '+(end.well?'고압 분출':'대량 채취')+' '+fmt(end.litres)+' L입니다.' : '아직 유전을 선택하지 않았습니다.';
    $('menu').oninput=render;
    $('view').onclick = () => { cumulative = !cumulative; render(); };
    $('sort').onclick = () => { byTime = !byTime; table(); };
    $('zoom').onclick = () => { zoom = zoom === 1 ? 1.5 : zoom === 1.5 ? 2 : 1; chart(); };
    $('left').onclick = () => select(stages[stages.indexOf(selected)-1]);
    $('right').onclick = () => select(stages[stages.indexOf(selected)+1]);
    for (const id of ['bars','rows']) {
        $(id).onclick = e => {
            const target = e.target.closest('[data-stage]');
            if (target) {
                select(stages.find(s => s.id === Number(target.dataset.stage)));
                if (window.innerWidth <= 880) $('detail').scrollIntoView({block:'start'});
            }
        };
    }
    function select(s) {
        if (!s) return;
        selected = s;
        document.querySelectorAll('[data-stage]').forEach(el => {
            const on = Number(el.dataset.stage) === s.id;
            el.classList.toggle('on', on);
            if (el.tagName === 'BUTTON') el.setAttribute('aria-pressed', String(on));
        });
        detail();
    }
    function chart() {
        const maximum = Math.max(...stages.map(s => cumulative ? s.cum : s.time),1);
        $('bars').style.minWidth = Math.max(320, stages.length * 61 * zoom) + 'px';
        $('bars').style.gridTemplateColumns = 'repeat(' + stages.length + ',1fr)';
        $('view').textContent = cumulative ? '누적 시간' : '구간 시간';
        $('view').setAttribute('aria-pressed',String(cumulative));
        $('zoom').textContent = '확대 ' + Math.round(100*zoom) + '%';
        $('bars').innerHTML = stages.map(s => {
            const value = cumulative ? s.cum : s.time;
            return '<button data-stage="' + s.id + '" aria-label="' + s.id + '스테이지 ' + clock(value) +
                '" aria-pressed="' + (selected===s) + '" class="' + (selected===s ? 'on' : '') +
                '" title="' + fmt(s.goal) + ' m · ' + clock(value) + '"><span>' + clock(value) +
                '</span><i style="height:' + Math.max(3, Math.round(113*value/maximum)) + 'px"></i><b>' +
                s.id + '</b></button>';
        }).join('');
    }
    function table() {
        const order = byTime ? [...stages].sort((a,b) => b.time - a.time) : stages;
        $('sort').textContent = byTime ? '긴 시간순' : '스테이지순';
        $('rows').innerHTML = order.map(s =>
            '<tr data-stage="' + s.id + '" class="' + (s === selected?'on':'') + '"><th><button data-stage="' +
            s.id + '" aria-pressed="' + (s===selected) + '">' + String(s.id).padStart(2,'0') + '</button></th><td>' +
            fmt(s.goal) + '</td><td class="gold">' + clock(s.time) + '</td><td>' + clock(s.cum) + '</td><td>' +
            s.rows.length + '</td><td>' + change(s.first.speed,s.last.speed,'×') + '</td><td>' +
            change(s.first.crew,s.last.nextCrew) + '</td><td>' + s.count + '</td><td>' + fmt(s.lateral) + '</td></tr>').join('');
    }
    function detail() {
        const s = selected, a = s.first, b = s.last;
        const prev=stages[stages.indexOf(s)-1]?.last;
        const gain=key=>fmt(b[key]-(prev?.[key]??0));
        $('left').disabled = s === stages[0];
        $('right').disabled = s === stages.at(-1);
        $('stage').textContent = '스테이지 ' + s.id;
        const stat = (title,n) => '<div><dt>' + title + '</dt><dd>' + n + '</dd></div>';
        const line = (title,n) => '<div class="line"><span>' + title + '</span><b>' + n + '</b></div>';
        const reasonNames = {spent:'회차 마침',idle:'정체 종료',collapsed:'쓰러짐',installed:'설치 완료',cleared:'목표 달성'};
        $('card').innerHTML = '<div class="depth">' + fmt(s.goal) + ' m <b>' + clock(s.time) +
            '</b></div><dl>' + stat('채굴 시간',clock(s.play)) + stat('메뉴 가정',clock(s.time - s.play)) +
            stat('게임 내 시간',clock(s.sim)) + stat('정체 종료',s.stops + '회') +
            stat('탐사 타격 · 좌우',sum(s.rows,'leftPicks')+' · '+sum(s.rows,'rightPicks')) +
            stat('광맥 발견 · 좌우',gain('leftVeins')+' · '+gain('rightVeins')) +
            stat('옆 광맥 칸',gain('veinCells')) + stat('인부 집결',sum(s.rows,'rallies')+'회') +
            stat('광맥·균열 정산',fmt(sum(s.rows,'veinPayouts'))+'회') +
            stat('정산한 칸',fmt(sum(s.rows,'paidVeinCells'))) +
            stat('목표 도달 후 추가 출발',s.extraTrips.length + '회') +
            stat('추가 출발 채굴 시간',clock(sum(s.extraTrips,'playSec'))) +
            stat('획득한 유물 누계',b.relics + ' / 20') +
            (b.tiles == null ? '' : stat('직접 타격',fmt(sum(s.rows,'picks')) + '회') +
             stat('탐사 누계',b.finds + '곳') + stat('운반로 누계',fmt(b.roads) + '칸') +
             stat('인계 누계',fmt(b.relays) + '회') + stat('원유 시료',b.samples + ' / 5') +
             (b.fieldSales == null ? stat('회수 수레',sum(s.rows,'cartLoads') + '짐') :
              stat('현장 자동 정산',sum(s.rows,'fieldSales') + '회') +
              stat('출정 종료 시 잔여 짐',sum(s.rows,'cartLoads') + '개'))) +
            stat('다음 구간',b.entered === 0 ? (b.reason === 'installed' ? '송유관 설치' : '진행 중') :
                BigInt(b.feeCents) > 0n ? compact(BigInt(b.feeCents)) : '자동 해금') +
            stat('유료 고용',s.hires + '명') + stat('스킬 구매',sum(s.rows,'skills') + '회') +
            stat('자동 투척',s.count + '회') + stat('다음 배속',b.nextSpeed + '×') + '</dl>' +
            '<h3>판매 수입 <strong>' + cash(s.income) + '</strong></h3>' + mix(s.sources) +
            '<div class="ledger">' +
            (b.heartCents == null || money(s.rows,'heartCents') === 0n ? '' :
              line('심장 유물 추가 지급',cash(money(s.rows,'heartCents')))) +
            line('다음 스테이지 해금',cash(money(s.rows,'feeCents'))) +
            line('스킬 구매 및 고용',cash(money(s.rows,'shopCents'))) + line('유지비', cash(money(s.rows,'upkeepCents'))) +
            line('마지막 잔액',cash(b.balanceCents)) + '</div><h3>강화 상태 <small>마지막 회차 기준</small></h3>' +
            line('플레이어 범위 · 배낭','Lv. ' + b.range + ' · ' + b.pack) +
            line('인부 범위 · 배낭','Lv. ' + b.crewRange + ' · ' + b.crewPack) +
            line('자동 투척 범위 · 주기','Lv. ' + b.radius + ' · ' + b.interval) +
            '<details><summary>회차별 기록 ' + s.rows.length + '건</summary><div class="turns">' +
            s.rows.map(r => '<div><b>' + r.shift + '회 · ' + clock(r.playSec) + ' · ' + r.speed + '×' + ' · 탐사 ' + (r.leftPicks+r.rightPicks) + '회' + '</b><span>' +
                (reasonNames[r.reason] || r.reason) + ' · ' + fmt(r.depth) + ' m</span><small>인부 ' + r.crew + '명 · 투척 ' + r.blasts +
                '회 · 고용 ' + r.hires + '명 · 강화 ' + r.skills + '회</small></div>').join('') + '</div></details>';
    }
    function render() {
        const sec = Number($('menu').value);
        $('menuValue').textContent = sec + '초';
        $('total').textContent = clock(active + sec * menuCount);
        $('extra').textContent = '회차 사이 ' + menuCount + '번 · 합계 ' + clock(sec * menuCount);
        let running = 0;
        for (const s of stages) {
            s.time = s.play + s.menus * sec;
            s.cum = running += s.time;
        }
        $('note').textContent = sec ? '구간과 누적 시간에 메뉴 대기 포함' : '채굴·이동·판매 합계 · 배속 적용';
        chart(); table(); detail();
    }
    render();
}
function crewExperiments(files) {
    if(!files.length)return '';
    if(files.length!==2 && files.length!==3)throw new Error('Pass the order and hazard experiments');
    function pairs(file, key, a, b){
        const d=JSON.parse(fs.readFileSync(file,'utf8').replace(/^\uFEFF/,''));
        const map=new Map();
        if(d.status!=='passed' || !d.rows.length || d.rows.length!==d.passed)throw new Error('Incomplete experiment');
        for(const r of d.rows){
            if(!r.ok || (r[key]!==a && r[key]!==b))throw new Error('Unexpected variant');
            const id=[r.seed,r.stage,r.count,r.x,r.y].join('/');
            if(!map.has(id))map.set(id,[]);
            const pair=map.get(id), variant=+(r[key]===b);
            if(pair[variant])throw new Error('Duplicate experiment');
            pair[variant]=r;
        }
        if([...map.values()].some(p=>!p[0]||!p[1]))throw new Error('Missing pair');
        return [...map.values()];
    }
    const jobs=pairs(files[0],'order','Down','Ore');
    const lava=pairs(files.at(-1),'enabled',false,true);
    const diffs=jobs.map(([a,b])=>100*(b.money/a.money-1)).sort((a,b)=>a-b);
    if(!diffs.every(Number.isFinite))throw new Error('Invalid comparison');
    const mid=(diffs[Math.floor(diffs.length/2)]+diffs[Math.floor((diffs.length-1)/2)])/2;
    const mean=(p,i,k)=>(p.reduce((v,r)=>v+r[i][k],0)/p.length).toFixed(2);
    const repeat=i=>lava.filter(p=>p[i].immediate).length;
    return '<section class="box drill" id="crew-trials"><h2>작업 지시와 용암 재접촉</h2>'+
        '<p>완주와 별개로 인부만 일하게 했습니다. 같은 스테이지, 지형, 인원과 장비의 두 조건을 짝지어 최대 게임 시간 180초 동안 비교했습니다. 플레이어 타격과 자동 투척은 제외했습니다.</p>'+
        '<p><b>광석 우선</b>　5·7·8단계에서 광석 우선의 판매액이 깊이 우선보다 높았던 경우는 '+diffs.filter(x=>x>0).length+' / '+diffs.length+'쌍입니다. 쌍별 판매액 변화의 중앙값은 '+mid.toFixed(1)+'%입니다. 평균 하강 거리는 '+mean(jobs,0,'depth')+' m에서 '+mean(jobs,1,'depth')+' m로 바뀌었습니다.</p>'+
        '<p><b>용암 재접촉</b>　별도 검사에서 같은 지점에 바로 다시 닿은 사례는 '+repeat(0)+' / '+lava.length+'에서 '+repeat(1)+' / '+lava.length+'로 줄었습니다. 소수의 지점에서 첫 사고 뒤 대응을 재현한 결과로 전체 사망 확률을 추정할 수 없습니다.</p></section>';
}
const pathArgs=process.argv.slice(4);
const drill=pathArgs[0] && !pathArgs[0].startsWith('--') && path.basename(pathArgs[0])!=='result.json' ?
    drillPanel(pathArgs.shift()) : '';
const marker=pathArgs.indexOf('--experiments');
const crewSection=marker<0?'':crewExperiments(pathArgs.slice(marker+1));
const comparison=comparePaths(pathArgs.slice(0,marker<0?undefined:marker));
const html = `<!doctype html>
<html lang="ko">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>DEEP MINE · 스테이지별 플레이 시간</title>
<style>
:root{color-scheme:dark;--ink:#eaf1fc;--muted:#a3b4ca;--base:#0b1020;--panel:#151f34;--edge:#2a3953;--gold:#ffcb71;--mint:#5ee2c4;--violet:#b8a5ff}
*{box-sizing:border-box}body{margin:0;background:linear-gradient(#192744 0%,var(--base) 305px);color:var(--ink);font:15px/1.55 "Malgun Gothic","Apple SD Gothic Neo",system-ui,sans-serif;font-variant-numeric:tabular-nums;word-break:keep-all}
main{width:min(1352px,96%);margin:auto;padding:36px 12px 44px}header,.row,.line,h3,.depth,.turns>div{display:flex;align-items:center;justify-content:space-between;gap:10px}
header{position:relative;align-items:end;margin:0 4px 24px}
header svg{width:clamp(210px,30%,376px);height:auto;align-self:flex-end}
h1,h2,h3,p,dl,dd{margin:0}h1{font-size:clamp(24px,3vw,38px);letter-spacing:-.05em;line-height:1.35;margin:6px 0 8px}
h2{font-size:18px;letter-spacing:-.03em}h3{font-size:14px;margin:18px 0 10px}
strong,.gold,.on b{color:var(--gold)}p,small,dt,.line span,th,.muted{color:var(--muted)}
small,.muted,dt{font-size:13px}p{font-size:14px}b,strong{font-weight:700}
.eyebrow{display:flex;align-items:center;gap:14px;color:var(--mint);font-size:13px;font-weight:bold}
.logo{font:bold 15px/1.5 Consolas,monospace;letter-spacing:.14em;color:var(--gold);text-shadow:0 2px #774026}
.box{background:var(--panel);border:1px solid var(--edge);border-radius:9px;padding:20px;box-shadow:0 3px 0 rgba(0,0,0,.18);min-width:0}
.highlights,.middle{display:grid;gap:16px}.highlights{grid-template-columns:1fr 1.04fr 1.4fr;margin-bottom:16px}
.estimate{background:linear-gradient(120deg,#23334d,#182336);border-top:3px solid var(--gold)}
.large{font-size:clamp(31px,3vw,42px);font-weight:700;line-height:1.25;letter-spacing:-.035em;margin:4px 0 12px;color:var(--gold)}
#menu{display:block;width:100%;accent-color:var(--gold);margin:8px 0;cursor:pointer}
#menuValue{color:var(--gold);font-weight:bold}.data{display:grid;grid-template-columns:1fr 1fr;gap:16px;align-content:center}
.data b,.data small{display:block}.data b{font-size:22px;line-height:1.4;margin:2px 0}.data small{font-size:12px}
.data>div:nth-child(odd){border-right:1px solid var(--edge)}
#quiet{font-size:12px;border-radius:4px;border:1px solid #405777;padding:1px 6px;color:#bed5ee}
#income .large{color:var(--mint);font-size:30px;margin-bottom:16px}
.meter{height:11px;display:flex;gap:2px;border-radius:2px;overflow:hidden;background:#0c1424}
.meter i{display:block;flex-shrink:1}.split{margin-top:12px;display:grid;grid-template-columns:1fr 1fr;gap:8px}.split span{font-size:12px}.split b{display:block;font-size:15px}
button{font:inherit;font-size:13px;font-weight:700;border:1px solid #415473;border-radius:5px;color:var(--ink);background:#202f48;padding:7px 12px;cursor:pointer}
button:hover{border-color:var(--mint);color:var(--mint)}button:disabled{opacity:.35;cursor:default}
button:focus-visible,input:focus-visible,summary:focus-visible{outline:2px solid var(--mint);outline-offset:3px}
.controls{display:flex;gap:6px;align-items:center}.controls button{min-width:90px}
.hscroll{overflow-x:auto;scrollbar-width:thin;scrollbar-color:#445d7f var(--base)}
#bars{display:grid;margin-top:10px;height:184px;align-items:stretch;background:repeating-linear-gradient(to top, transparent 0,transparent 36px,#263653 37px,transparent 38px)}
#bars button{display:flex;flex-direction:column;align-items:center;justify-content:end;gap:5px;background:transparent;border:0;padding:4px 1px}
#bars button:hover,#bars button.on{background:#ffffff08}
#bars button:focus-visible{outline-offset:-3px}#bars span{font-size:12px;font-family:Consolas,monospace;color:#c5d6ec}
#bars button.on span,#bars button.on b{color:var(--gold)}
#bars i{display:block;width:61%;max-width:76px;background:repeating-linear-gradient(to bottom,#489e9f 0,#489e9f 9px,#3d8f93 9px,#3d8f93 11px);border-top:3px solid var(--mint);box-shadow:inset -5px 0 #19344c26}
#bars button.on i,#bars button:hover i{background:repeating-linear-gradient(to bottom,#d28a43 0,#d28a43 9px,#bf783b 9px,#bf783b 11px);border-top-color:var(--gold)}
#bars b{font-size:13px;color:#b2c6dd}
.middle{grid-template-columns:minmax(0,1.68fr) minmax(380px,1fr);margin:16px 0;align-items:start}
#detail{position:sticky;top:10px;border-top:3px solid var(--gold)}
#detail .controls button{min-width:39px;padding:5px 11px;font-size:17px;line-height:1.2}
.depth{margin-top:5px;font-size:21px;font-weight:700;color:var(--mint)}.depth b{font-size:25px;color:var(--gold)}
dl{display:grid;grid-template-columns:1fr 1fr;gap:8px 16px;padding:14px 0;margin-top:10px;border-block:1px solid var(--edge)}
dl>div{display:flex;align-items:center;justify-content:space-between;gap:4px}dd{font-weight:700}
#card h3 strong{font-size:16px;color:var(--mint);overflow-wrap:anywhere}#card h3 small{font-weight:400}
.line{font-size:14px;padding:3px 0;overflow-wrap:anywhere}.ledger{padding-block:12px;margin-top:14px;border-block:1px solid var(--edge)}
details{border-top:1px solid var(--edge);margin-top:16px;padding-top:12px}
summary{cursor:pointer;font-size:14px;color:#c7d7ef;font-weight:700}
.turns{max-height:240px;overflow:auto}.turns>div{padding:10px 6px;font-size:13px;flex-wrap:wrap;gap:3px 12px;border-bottom:1px solid var(--edge)}
.turns small{width:100%;font-size:12px}
.list{padding-inline:12px}.list .row,.list p{padding-inline:8px}
table{border-collapse:collapse;width:100%;font-size:14px;margin:13px 0 10px;white-space:nowrap;text-align:right}
td,th{padding:7px 9px;border-bottom:1px solid #28364d}th{font-size:13px;font-weight:400}
th:first-child{text-align:center}tbody tr{cursor:pointer}tbody tr:hover{background:#203148}
tbody tr.on{background:#393544;box-shadow:inset 3px 0 var(--gold)}tbody tr.on button{color:var(--gold);background:#504333;border-color:#886139}
tbody button{padding:3px 10px;font-size:13px}td:nth-child(4){font-weight:bold}td:nth-child(7){color:var(--mint)}
.list p{font-size:12px}footer{padding:8px 4px;max-width:1050px}footer h2{font-size:16px;margin-bottom:8px}footer p{margin-top:6px}
@media(max-width:1110px){.highlights{grid-template-columns:1fr 1fr}#income{grid-column:1/-1;display:grid;align-items:center;grid-template-columns:1fr 2fr;gap:10px}
#income .large{margin-bottom:0}.middle{grid-template-columns:minmax(0,1fr) 367px}.middle .box{padding:15px 12px}td,th{padding-inline:5px}.split{gap:3px}.split b{font-size:14px}}
@media(max-width:880px){.middle{grid-template-columns:1fr}#detail{position:static}header svg{display:none}main{padding:18px 6px}#bars{height:178px}}
@media(max-width:660px){.highlights{grid-template-columns:1fr;gap:10px}#income{display:block}#income .large{margin-bottom:12px}
.box{padding:14px 12px}.data{gap:10px}.data>div{padding-left:8px}.data b{font-size:19px}.eyebrow{gap:8px;flex-wrap:wrap}
header{margin-bottom:14px}.row{flex-wrap:wrap}.chart .controls{width:100%}.chart .controls button{flex:1}
h2{font-size:17px}td,th{font-size:13px;padding-inline:7px}
table th:first-child{position:sticky;left:0;z-index:1;background:var(--panel)}dl{font-size:13px;column-gap:12px}.split span{font-size:11px}}
.drill .data{grid-template-columns:repeat(auto-fit,minmax(126px,1fr));margin-top:14px}.drill b{color:var(--mint)}
@media(max-width:370px){.split{grid-template-columns:1fr}.split div{display:flex;justify-content:space-between;align-items:center}dl>div{display:block}}
@media print{body{print-color-adjust:exact;-webkit-print-color-adjust:exact}main{padding:0}#bars{min-width:0!important}.hscroll{overflow:visible}button{padding:2px}.middle{display:block}#detail{break-inside:avoid}}
.cross-sections{display:grid;gap:12px;grid-template-columns:repeat(3,minmax(0,1fr));text-align:center}.cross-sections svg{display:block;width:100%;margin:8px 0;border-radius:10px;background:repeating-linear-gradient(#0d1425 0 19.6%,#1c2941 19.6% 20%)}
@media(max-width:540px){.cross-sections{grid-template-columns:1fr}.cross-sections svg{max-width:280px;margin:6px auto}}
a{color:var(--mint);text-decoration-thickness:1px;text-underline-offset:3px}#review p,#evidence p{line-height:1.78;max-width:1040px;font-size:14px;margin:12px 0}#paths p{line-height:1.7}
.switch{display:flex;align-items:center;gap:17px;flex-wrap:wrap;margin:0 0 18px}.switch select{font:inherit;border:1px solid #61718e;border-radius:7px;padding:9px 12px;color:var(--gold);background:#151f34;width:min(100%,350px)}.anchor{color:var(--gold);margin-top:32px}.anchor+p{margin-bottom:18px}
#exploreStats{margin:0 0 16px;border-top:3px solid var(--mint)}
#exploreGrid{grid-template-columns:repeat(4,minmax(0,1fr));gap:12px 18px}
#exploreGrid>div{border:0;border-bottom:1px solid var(--edge);padding:0 0 6px}
#exploreGrid b{font-size:19px}#exploreGrid>div:nth-child(-n+4) b{color:var(--gold)}
#exploreStats p{margin:12px 0 0;line-height:1.7}
#paths th,#paths td{white-space:nowrap}
#paths td:nth-child(2){text-align:left}
@media(max-width:670px){#exploreGrid{grid-template-columns:repeat(2,minmax(0,1fr))}}
</style></head>
<body><main>
<header><div><div class="eyebrow"><span class="logo">DEEP MINE</span><span id="finish"></span></div>
<h1>스테이지별 플레이 시간</h1>
<p>새 게임부터 이어진 한 경로의 자동 플레이 기록입니다. 아래 비교표에서 경로별 시간을 확인할 수 있습니다. 메뉴나 고민하는 시간은 기본 합계에 넣지 않았습니다.</p></div>
<svg viewBox="0 0 156 40" shape-rendering="crispEdges" aria-hidden="true">
<path fill="#45527c" d="M0 36h8v-4h6v-4h3v-2h5v-5h6v4h4v4h4v-3h5v-4h5v-3h4v-4h8v4h5v4h5v4h6v4h26v-8h8v-6h5v-6h7v4h3v4h4v5h4v6h6v-3h9v4h4v4h6v4H0z"/>
<path fill="#c27a58" d="M58 27h2v-5h3v-4h5v-2h10v2h5v4h3v5h2v9H58z"/>
<path fill="#ffcb71" d="M60 26h2v-5h3v-2h16v2h3v5h2v3H60zM27 7h1v1h-1zM47 9h3v1h-3zM48 8h1v3h-1zM143 17h1v1h-1z"/>
<path fill="#273859" d="M0 38h14v-4h9v-4h6v-3h7v4h7v3h6v-3h5v-3h5v3h9v2h10v-3h5v-5h6v-4h10v4h9v3h12v4h6v-4h7v5h7v3h11v4H0z"/>
<path fill="none" stroke="#090f20" d="M24 27L76 17L116 6" />
<path fill="#0c162c" d="M105 9h22v4h-2v23h-4v-7h-10v7h-4V13h-2z"/>
<path fill="#344567" d="M111 15h10v11h-10z"/>
<path fill="none" stroke="#0c162c" stroke-width="2" d="M111 15l10 11m-10 0l10-11" />
<path fill="#91614c" d="M102 9h2V7h3V5h18v2h3v2h2v2h-28zM8 37h147v2H8z"/>
<path fill="#ffce75" d="M109 11h3v2h-3zm5 0h3v2h-3zm5 0h3v2h-3zM50 23h7v2h-7zm34-9h6v2h-6zM114 1h8v2h-8z"/>
<path fill="#121e35" d="M113 1h1v4h-1zM49 24h9v5h-9zm34-9h8v5h-8zM16 32h21v4H16z"/>
<path fill="#91dacb" d="M18 30h5v2h-5zm6-2h5v4h-5zm6 2h4v2h-4z"/>
</svg></header>
<div class="switch"><label for="route">진행 경로</label>
<select id="route">${routes.map((r,i)=>'<option value="'+i+'">'+r.title+'</option>').join('')}</select>
<small>경로를 바꾸면 시간, 수입, 단계별 기록이 함께 바뀝니다.</small></div>
<section class="highlights">
<div class="box estimate"><div class="row"><b>예상 소요 시간</b><span id="quiet">시뮬레이션</span></div>
<div class="large" id="total" aria-live="polite"></div>
<label class="row" for="menu"><span>회차당 메뉴 시간</span><output id="menuValue"></output></label>
<input type="range" min="0" max="120" step="5" value="0" id="menu">
<small id="extra"></small></div>
<div class="box data">
<div><small>진행 시간 · 배속 적용</small><b id="active"></b><small>채굴·이동·판매 포함</small></div>
<div><small>게임 내 시간</small><b id="sim"></b><small>배속 적용 전</small></div>
<div><small>총 채굴 회차</small><b id="shifts"></b><small id="idle"></small></div>
<div><small>마지막 인부 수</small><b id="crew"></b><small id="auto"></small></div></div>
<div class="box" id="income"><div><div class="row"><b>총 판매 수입</b><small>투척 <span id="blasts"></span></small></div><div class="large" id="gross"></div></div><div id="totalMix"></div></div>
</section>
<section class="box drill" id="exploreStats">
<h2 id="exploreHeading"></h2><div class="data" id="exploreGrid" aria-live="polite"></div>
<p id="wellChoice"></p>
<p>단서나 유물 신호를 따라 좌우로 조준한 주문 중 실제로 땅을 캔 횟수만 타격으로 셉니다. 직하, 발판 정리, 우회 굴착은 제외합니다. 옆 광맥은 플레이어가 직접 발견한 모든 경우를 기록하므로 아래를 파다가 발견할 수도 있습니다. 시간은 출발부터 잰 누계이며 기록이 없으면 —로 표시합니다.</p>
</section>
<section class="box chart">
<div class="row"><div><h2>깊이에 따른 진행 속도</h2><small id="note"></small></div>
<div class="controls"><button id="view" aria-label="구간과 누적 시간 전환"></button><button id="zoom" aria-label="그래프 가로 확대"></button></div></div>
<div class="hscroll"><div id="bars"></div></div></section>
<section class="middle">
<div class="box list"><div class="row"><h2>스테이지 기록</h2><button id="sort" aria-label="정렬 순서 전환"></button></div>
<div class="hscroll"><table aria-label="스테이지별 시간과 채굴 상태">
<thead><tr><th>단계</th><th>목표 m</th><th>구간 시간</th><th>누적 시간</th><th>회차</th><th>배속</th><th>인부</th><th>투척</th><th>좌우 탐사</th></tr></thead><tbody id="rows"></tbody></table></div>
<p>막대나 행을 선택해 세부 기록을 확인하세요. 배속은 첫 출발부터 마지막 출발까지, 인부는 첫 출발부터 마지막 고용 후까지의 변화입니다. 누적 시간은 정렬과 관계없이 진행 순서를 기준으로 합니다.</p></div>
<aside id="detail" class="box"><div class="row"><h2 id="stage"></h2><div class="controls"><button id="left" aria-label="이전 스테이지">←</button><button id="right" aria-label="다음 스테이지">→</button></div></div><div id="card" aria-live="polite"></div></aside></section>
${comparison}
<h2 class="anchor">세부 분석　·　${routes[0].title}</h2><p>아래 갱도와 수입 자료는 기준 기록을 사용합니다. 위의 경로 선택과 관계없이 같은 기록을 보여 줍니다.</p>
${mineSections()}
${crewSection}
${drill}
${reviewPanel()}
<footer><h2>계산 기준</h2>
<p>기준 기록에서 회수한 유물은 ${shifts.at(-1).relics}종입니다. 목표 깊이를 채우면 다음 거점이 열립니다. 700 m 아래에서는 100 m마다 채굴 속도가 1.5배, 2배, 2.5배로 오릅니다. 인부의 이동 가속은 장화의 최고 속도까지만 적용됩니다. 표의 배속은 별도로 구매한 게임 배속입니다.</p>
<p>게임의 채굴·이동·판매 코드를 .NET에서 초당 60번 실행했습니다. 목표에 처음 도달한 회차를 마친 뒤 같은 구간에서 다시 출발한 횟수와 그때 쓴 채굴 시간을 따로 표시했습니다. 목표 깊이 이후 추가 출발은 0회가 정상입니다.</p>
<p>채굴 시간에는 출발 시 사용할 수 있는 최고 배속을 적용했습니다. 메뉴 시간은 기본 0초이며 슬라이더는 상단 시간과 단계별 기록에만 적용됩니다. 분과 초를 표시하고 한 시간이 넘으면 앞에 시간을 붙입니다. 화면 렌더링과 컴퓨터의 계산 시간은 제외했습니다.</p>
<p id="ending"></p>
<p>대기실에서는 살 수 있는 배속을 우선 구매했습니다. 이력서의 실제 능력치와 장비 가격을 비교해 인부와 스킬을 늘렸습니다. 인부 수에는 최초 합류와 유물로 합류한 인부도 포함합니다.</p>
<p>플레이어가 광맥이나 균열을 터뜨리면 그 타격으로 캔 모든 칸을 즉시 정산합니다. 옆 광맥 칸은 좌우 광맥에서 연쇄로 열린 칸만 셉니다. 자동 투척은 출정 후 첫 60게임초에만 작동하며 폭발 때 정산합니다. 플레이어와 인부의 배낭은 판매한 짐만 집계합니다. 총 판매 수입에서 해금비나 고용비를 차감하지 않습니다. 금액의 K, M, B, T는 각각 천, 백만, 십억, 조를 뜻합니다.</p>
<p id="reason"></p></footer>
</main>
<script>const logs=${JSON.stringify(routes.map(r=>r.log))};
const switchRun=document.getElementById('route');
const display=${show.toString()};
switchRun.onchange=()=>display(logs[+switchRun.value]);
switchRun.onchange();</script></body></html>`;
fs.writeFileSync(output, html, 'utf8');
