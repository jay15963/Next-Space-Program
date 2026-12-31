import {readFileSync} from 'node:fs'
const pilots=['B','C']
export {uid,positive,same,close,fields,need,one,ordered,readText,jsonLines,sameStock}
const uid=s=>/^[a-f0-9]{32}$/.test(s), positive=s=>/^[1-9]\d*$/.test(s)
const same=(a,b)=>a.length===b.length && [...a].sort().join(',')===[...b].sort().join(',')
const close=(a,b,e=2e-5)=>Number.isFinite(+a)&&Number.isFinite(+b)&&Math.abs(a-b)<=e
const fields=x=>Object.fromEntries([...x.matchAll(/(?:^|\s)([a-zA-Z]\w*)=([^\s]*)/g)].map(m=>[m[1],m[2]]))
function need(ok,reason){if(!ok)throw Error(reason)}
function one(rows,reason){need(rows.length===1,reason+' (found '+rows.length+')');return rows[0]}
function ordered(rows,reason) {need(rows.every((v,i)=>Number.isFinite(v)&&(!i||v>rows[i-1])),reason)}
function readText(f){return readFileSync(f,'utf8').replace(/^\uFEFF/,'')}
function jsonLines(text){return text.trim().split(/\r?\n/).filter(Boolean).map(line=>JSON.parse(line))}
export function trace(text,role){
  const data={role,rows:[],layout:[],hold:[],clock:[],craft:[],metrics:[],periodic:[],blocked:[]}
  let last=-1,h=null,layout=null,utRow=null
  for (const line of text.trim().split(/\r?\n/)){
    const m=line.match(/^(\d+\.\d+|\d+) (.+)$/)
    need(m && +m[1]>=last,role+' bad trace time or incomplete line: '+line.slice(0,65));last=+m[1]
    const body=m[2]
    if (/^(ERROR|claim timeout|cmd halt)/.test(body)) throw Error(role+' probe failure: '+line)
    if (/^(RX |NEAR )/.test(body))continue
    const [kind,value,short,state,, ,owners]=body.split(' ')
    const r={...fields(body),at:last,kind,value,body}
    data.rows.push(r)
    if (kind==='BLOCK')data.blocked.push(body)
    if (kind.startsWith('UT=')){
      need(r.role===role&&Number.isFinite(+r.UT)&&r.scene===value,role+' invalid periodic trace')
      data.periodic.push(utRow=r)
    }
    if(kind==='CLOCK'||kind==='HOLD'){
      need(r.role===role && positive(r.session)&&positive(r.serial)&&Number.isFinite(+r.clock)&&
        utRow && utRow.UT===value && utRow.focus===r.focus && utRow.scale===r.scale && utRow.scene===r.scene,role+' mismatched clock or UT line')
      r.ut=+value;r.loss=[];r.periodic=utRow;data.clock.push(r)
      h=kind==='HOLD'?r:null
      if(h)data.hold.push(h)
      else need(r.incident==='0'&&r.total==='0'&&r.warning==='0',role+' stale normal frame')
    }
    if(kind==='LOSS'){
      need(h && h.serial===r.serial&&h.incident===r.incident&&h.warning===r.warning&&h.value===r.value,role+' orphan LOSS')
      h.loss.push(r)
    }
    if(kind==='CRAFT'){r.ut=+value;data.craft.push(r)}
    if(kind==='M'){r.ut=+value;r.short=short;r.state=state;r.owners=owners;data.metrics.push(r)}
    if(kind==='LAYOUT'){
      need(!layout,role+' missing IDS')
      const content=body.slice(body.indexOf(' ',7)+1).trim()
      layout={at:last,ut:+r.UT,ships:content.split(' ; ').map(s=>{
        const hit=s.match(/^([a-f0-9]{8})\/(True|False)\/(True|False)\[([\d,]*)\]$/)
        need(hit,role+' unreadable layout: '+s)
        return {short:hit[1],parts:hit[4]?hit[4].split(','):[]}
      })}
    }
    if(kind==='IDS'){
      const ids=value?.split(',')??[]
      need(layout&&layout.ships.length===ids.length&&new Set(ids).size===ids.length&&ids.every((id,i)=>uid(id)&&id.startsWith(layout.ships[i].short)),role+' wrong LAYOUT/IDS')
      layout.ships.forEach((v,i)=>v.id=ids[i]);data.layout.push(layout);layout=null
    }
  }
  need(!layout,role+' incomplete layout')
  for(const f of data.hold) need(f.loss.length===+f.total,role+' incomplete LOSS snapshot')
  data.event=prefix=>data.rows.filter(x=>x.body===prefix||x.body.startsWith(prefix+' '))
  data.single=prefix=>one(data.event(prefix),role+' '+prefix)
  data.single('ready role='+role+' wire=3');data.single('Instrumentation ready')
  need(data.clock.length>=2 && new Set(data.clock.map(r=>r.session)).size===1,role+' missing or mixed sessions')
  need(data.clock.every((r,i)=>!i||BigInt(r.serial)>=BigInt(data.clock[i-1].serial)),role+' reordered serial')
  data.session=data.clock[0].session
  return data
}
export function inventory(row,parts){
  const inv=new Map(),sum={LiquidFuel:0,Oxidizer:0,ElectricCharge:0}
  for(const entry of row.tanks.split(',')){
    const [part,k,v,...extra]=entry.split('/'),key=part+'/'+k
    need(!extra.length&&parts.includes(part)&&Object.hasOwn(sum,k)&&!inv.has(key)&&v!==''&&Number.isFinite(+v)&&+v>=0,'bad resource or duplicate '+key)
    sum[k]+=+v;inv.set(key,+v)
  }
  const engines=parts.length===5?1:parts.length===12?2:3
  for(const k of Object.keys(sum))need([...inv.keys()].filter(x=>x.endsWith('/'+k)).length===(k==='ElectricCharge'?(engines===3?4:2):engines),'missing tanks '+k)
  need(close(sum.LiquidFuel,row.LF,5e-9)&&close(sum.Oxidizer,row.Ox,5e-9)&&close(sum.ElectricCharge,row.ec,5e-9),'resource totals differ')
  return inv
}
function sameStock(a,b,charge,label){
  const keys=x=>[...x.keys()].filter(k=>charge||!k.endsWith('/ElectricCharge'))
  need(same(keys(a),keys(b))&&keys(a).every(k=>close(a.get(k),b.get(k),2e-8)),label+' amounts by part')
}
export function layouts(data,ids,partsets,returned=false){
  let split=returned
  need(data.layout.length,data.role+' no layout')
  for(const {ships,at} of data.layout){
    if(ships.length===2)split=true
    const expected=split?pilots:['B']
    need(same(ships.map(v=>v.id),expected.map(r=>ids[r])),data.role+' wrong vessels at '+at)
    for (const v of ships)need(same(v.parts,split?partsets[v.id===ids.B?'B':'C']:partsets.stack),data.role+' part mismatch at '+at)
  }
  need(split,data.role+' no separation')
}
export function localFreeze(data,link,role,id) {
  const rows=data.periodic.filter(x=>x.at>=link.cut&&x.at<(link.restore??Infinity)&&x.scene==='FLIGHT')
  const first=rows.findIndex(x=>x.scale!==''&&+x.scale===0)
  need(first>=0&&rows[first].at-link.cut<=2,role+' not locally paused within 2 s')
  const freeze=rows.slice(first)
  need(freeze.at(-1).at-freeze[0].at>=4&&freeze.some(r=>r.link==='True'),role+' short local freeze')
  need(freeze.every(r=>r.focus===id&&+r.scale===0&&r.UT===freeze[0].UT),role+' local UT/focus movement')
  return {delay:freeze[0].at-link.cut,seconds:freeze.at(-1).at-freeze[0].at,ut:+freeze[0].UT,reads:freeze.length}
}
export function checkSnapshot(text,id,parts,role,inventoryEnd){
  const property=k=>text.match(new RegExp('^\\s*'+k+' = (\\S+)','m'))?.[1]
  need(property('pid')===id&&property('sit')===(role==='B'?'ORBITING':'LANDED')&&!text.includes('ModuleParachute'),role+' wrong saved status')
  if(role==='B'){
    const ecc=+property('ECC'),axis=+property('SMA')
    need(ecc>=0&&ecc<1&&axis*(1-ecc)>670000,'unsafe saved orbit')
  }else need(property('landed')==='True','no landed save')
  const items=text.split(/^PART\s*\r?\n\{/m).slice(1)
  const ids=items.map(v=>v.match(/^\s*uid = (\d+)/m)?.[1])
  need(same(ids,parts),role+' saved part IDs differ')
  const saved=new Map()
  for(const [i,v] of items.entries()){
    for(const m of v.matchAll(/\bname = (LiquidFuel|Oxidizer|ElectricCharge)\s+amount = ([^\s]+)/g)){
      const key=ids[i]+'/'+m[1]
      need(!saved.has(key)&&+m[2]>=0&&Number.isFinite(+m[2]),role+' malformed saved quantity')
      saved.set(key,+m[2])
    }
  }
  need(same([...inventoryEnd.keys()],[...saved.keys()]),role+' saved resource slots differ')
  sameStock(inventoryEnd,saved,false,role+' saved propellants')
  const charge=map=>[...map].reduce((s,[key,v])=>key.endsWith('/ElectricCharge')?s+v:s,0)
  return {stage:+property('stg'),lastUT:+property('lastUT'),charge:charge(saved),lastObservedCharge:charge(inventoryEnd)}
}
