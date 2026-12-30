"""Build a local, offline TC-BOX-001 comparison from the selected Unity run."""
from pathlib import Path
from hashlib import sha256
import json
import sys

folder = Path(sys.argv[1]).resolve()
report = json.loads((folder / "run.json").read_text("utf8"))
if report["suite"] != "Box" or sha256((folder / "Results.xml").read_bytes()).hexdigest() != report["xmlSha256"].lower():
    raise ValueError("Select the original Box run folder with matching XML")
groups = {k: [] for k in ("Push", "Reengage", "Contact")}
keys = "time step readX readY gunHeld jumpDown jumpHeld grounded control hp x y state pushing crouching holdingGun rawX rawDown rawGun rawJump".split()
for line in (folder / "trace.jsonl").read_text("utf8").splitlines():
    row = json.loads(line)
    if row["runId"] != report["runId"] or row["caseId"] != "TC-BOX-001":
        raise ValueError("Mixed run")
    if row["scenario"] in groups:
        rows = groups[row["scenario"]]
        if row["step"] != len(rows):
            raise ValueError("Nonsequential samples")
        rows.append({k: row[k] for k in keys})
times = [r["time"] for r in groups["Push"]]
if not times or not all([r["time"] for r in group] == times for group in groups.values()):
    raise ValueError("Mismatched timelines")
payload = json.dumps([report["runId"], groups], separators=(",", ":")).replace("<", "\\u003c")
template = """<!doctype html><html lang="ko"><meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>TC-BOX-001 · 입력과 위치 비교</title>
<style>
*{box-sizing:border-box}body{background:#f3f6fa;color:#14263e;font:16px/1.55 'Malgun Gothic',sans-serif;margin:0}
main{width:min(1080px,96%);margin:30px auto;padding:0 10px}h1{font-size:clamp(23px,3.5vw,34px);margin:8px 0}
small,footer{color:#475c72}section,article{background:white;border:1px solid #d3dde8;border-radius:14px;padding:18px}
section{margin:20px 0}#panels{display:grid;grid-template-columns:repeat(auto-fit,minmax(265px,1fr));gap:12px}
button{cursor:pointer;background:#f0f5fc;color:#23384c;border:1px solid #c9d7ea;border-radius:20px;padding:8px 14px;margin:4px}
button:focus,button:hover{background:#d3e6fe}input{width:100%;accent-color:#1d5aa6}output{font:700 18px monospace}
article{border-top:5px solid var(--color)}h2{margin:0;font-size:19px;color:var(--color)}svg{width:100%;display:block}
.data{font-size:14px;white-space:pre-line;font-variant-numeric:tabular-nums;line-height:1.9}
footer{margin-top:20px;font-size:14px}a{color:#154b8b}b{font-weight:700}
</style>
<main><small>UNITY PLAYMODE　 /　 TC-BOX-001　 /　 ZONE 4</small>
<h1>상자 옆에서 키 해제 후 이동과 점프 비교</h1>
세 조건 모두 같은 시점에 키 해제. 0.30초 뒤 오른쪽 이동, 1초 뒤 점프 입력.
그래프는 키를 뗀 위치를 기준으로 가로 이동량 표시. 위쪽은 오른쪽 이동.
<section><div id="marks"></div>
<input id="seek" type="range" min="0" aria-label="물리 스텝 선택">
<output id="clock"></output>　<small>0초에 키 해제 · 한 칸 0.02초 · 좌우 방향키로 이동</small>
</section><div id="panels"></div>
<footer>Unity 행동 기록 기준. 검은 세로선은 선택 시점, 파란 음영은 오른쪽 이동 입력 구간.
총을 든 상태와 사격 키 입력은 구분해 표시. 공중 이동은 접지 조건을 충족하지 않아 지상 조작 불능 집계에서 제외.
<p id="id"></p><a href="Results.xml">Unity XML</a>　<a href="trace.jsonl">행동 기록</a>　<a href="events.jsonl">이벤트</a></footer></main>
<script>
const [run,data]=__PAYLOAD__;
const get=id=>document.getElementById(id),seek=get('seek'),rows=data.Push;
const names=['일반 밀기','멈춘 뒤 복합 입력','접촉 순간 복합 입력'],colors=['#087667','#ba343b','#7a49a9'];
const zero=rows.findIndex(r=>Math.abs(r.time)<0.001),end=rows.length-1;
get('id').textContent=run;
seek.max=end;seek.value=zero+24;
const X=i=>12+264*i/end;
const Y=v=>56-v*14;
function render(){
 const i=+seek.value;
 get('clock').textContent=rows[i].time.toFixed(2)+'초 · step '+i;
 get('panels').replaceChildren();
 Object.values(data).forEach((list,j)=>{
  const r=list[i],dx=k=>list[k].x-list[zero].x,card=document.createElement('article');
  card.style.setProperty('--color',colors[j]);
  const path=list.map((_,k)=>X(k).toFixed(1)+','+Y(dx(k)).toFixed(1)).join(' ');
  card.innerHTML='<h2>'+names[j]+'</h2><svg viewBox="0 0 288 165" role="img" aria-label="시간별 가로 변위"><rect x="'+X(zero+15)+'" width="'+(X(zero+33)-X(zero+15))+'" y="5" height="150" fill="#e1efff"/><path d="M12 56H276 M'+X(zero)+' 5V155" stroke="#a7b9c8" stroke-dasharray="3 3"/><polyline points="'+path+'" stroke="'+colors[j]+'" stroke-width="2.8" fill="none"/><path d="M'+X(i)+' 5V155" stroke="#213246"/><circle cx="'+X(i)+'" cy="'+Y(dx(i))+'" r="4" fill="'+colors[j]+'"/></svg><div class="data"></div>';
  const keys=[r.rawX<0?'A':r.rawX>0?'D':'',r.rawDown?'S':'',r.rawGun?'O':'',r.rawJump?'Space':''].filter(Boolean).join(' + ')||'없음';
  const flags=[r.pushing?'밀기':'',r.crouching?'웅크리기':'',r.holdingGun?'총 들기':''].filter(Boolean).join(' · ')||'없음';
  card.lastChild.innerText=['보낸 키　'+keys,'게임 입력　X '+r.readX+'　Y '+r.readY+'　사격 '+Number(r.gunHeld),'점프　'+(r.jumpDown?'새로 누름':r.jumpHeld?'누르는 중':'없음'),'조작권 '+(r.control?'있음':'없음')+'　HP '+r.hp+'　'+(r.grounded?'접지':'공중'),'좌표　('+r.x.toFixed(2)+', '+r.y.toFixed(2)+')','가로 변위　'+dx(i).toFixed(2),r.state,flags].join(String.fromCharCode(10));
  get('panels').append(card);
 });
}
for(const [name,index] of [['접근',0],['다시 밀기',36],['입력 해제',zero],['오른쪽 이동',zero+24],['점프 시작',zero+50],['점프 반응',zero+59],['관측 종료',end]]){
 let b=document.createElement('button');b.textContent=name;b.onclick=()=>{seek.value=index;render()};get('marks').append(b);
}
seek.oninput=render;render();
</script></html>"""
(folder / "comparison.html").write_text(template.replace("__PAYLOAD__", payload), encoding="utf8")
