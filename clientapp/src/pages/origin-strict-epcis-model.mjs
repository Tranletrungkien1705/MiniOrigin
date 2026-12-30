import {originOwnerCurrent,freshOriginView,ORIGIN_VIEW_TTL_MS} from './origin-strict-record-model.mjs'
export const EP_STEPS=['Commissioning','Packing','Shipping','Customs','Receiving','Inspecting']
const bad=x=>!x||/[\\/%\u0000-\u001f\u007f-\u009f]/.test(x)
function family(path){
 const raw=String(path||'/').replace(/\/+$/,'').split('/')
 if(raw[0]!==''||raw.length<2)return null
 let first;try{first=decodeURIComponent(raw[1]).toLowerCase()}catch{return null}
 return !bad(first)&&first==='epcis'?{root:raw.length===2}:null
}
export const epcisFamilyHeld=(path,live=path)=>!!family(path)||!!family(live)
export function captureEpcisOwner(loc,browser=window){
 const w=browser.location,k=browser.history.state?.key||'default'
 if(!loc||!family(loc.pathname)?.root||!family(w.pathname)?.root||loc.key!==k||loc.search||loc.hash||w.search||w.hash)return null;
 return Object.freeze({pathname:w.pathname,search:w.search,hash:w.hash,key:k})
}
export {originOwnerCurrent as epcisOwnerCurrent}
const lease=()=>{const startedAt=Date.now(),startedMono=performance.now();return{startedAt,expiresAt:startedAt+ORIGIN_VIEW_TTL_MS,startedMono,expiresMono:startedMono+ORIGIN_VIEW_TTL_MS}}
const key=x=>typeof x==='string'&&x.length<=100&&x===x.trim()&&!bad(x)
const exact=(x,ks)=>x&&typeof x==='object'&&!Array.isArray(x)&&Object.keys(x).length===ks.length&&ks.every(k=>Object.hasOwn(x,k))
const guid=x=>typeof x==='string'&&/^[a-f0-9]{8}(-[a-f0-9]{4}){3}-[a-f0-9]{12}$/i.test(x)&&x!=='00000000-0000-0000-0000-000000000000'
const id=x=>Number.isSafeInteger(x)&&x>0&&x<=2147483647
const date=x=>typeof x==='string'&&/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d{1,7})?(?:Z|[+-]\d{2}:\d{2})?$/.test(x)&&Number(x.slice(11,13))<24&&Number(x.slice(14,16))<60&&Number(x.slice(17,19))<60&&Number.isFinite(Date.parse(x))&&new Date(x.slice(0,10)+'T00:00:00Z').toISOString().slice(0,10)===x.slice(0,10)
export const blankEpcisFilter=()=>({page:1,lotCode:'',step:''})
export const validEpcisFilter=f=>exact(f,['page','lotCode','step'])&&Number.isSafeInteger(f.page)&&f.page>=1&&f.page<=10000&&(f.lotCode===''||key(f.lotCode))&&(f.step===''||EP_STEPS.includes(f.step))
export function exactEpcisList(d,org,f){
 if(!guid(org)||!validEpcisFilter(f)||!exact(d,['orgId','page','pageSize','total','filters','items'])||d.orgId!==org||d.page!==f.page||d.pageSize!==25||
  !Number.isSafeInteger(d.total)||d.total<0||d.total>2147483647||!exact(d.filters,['lotCode','step'])||d.filters.lotCode!==f.lotCode||d.filters.step!==f.step||
  !Array.isArray(d.items)||d.items.length!==Math.max(0,Math.min(25,d.total-(f.page-1)*25)))return false
 const ids=new Set(),lotCodes=new Map(),lotIds=new Map()
 for(const r of d.items){
  if(!exact(r,['id','orgId','lotId','lotCode','step','sequence','eventTime','createdAt'])||!id(r.id)||r.orgId!==org||!id(r.lotId)||!key(r.lotCode)||
   ![null,...EP_STEPS].includes(r.step)||(r.sequence!==null&&!id(r.sequence))||!date(r.eventTime)||!date(r.createdAt)||
   f.lotCode!==''&&r.lotCode!==f.lotCode||f.step!==''&&r.step!==f.step||ids.has(r.id)||
   lotCodes.has(r.lotCode)&&lotCodes.get(r.lotCode)!==r.lotId||lotIds.has(r.lotId)&&lotIds.get(r.lotId)!==r.lotCode)return false
  ids.add(r.id);lotCodes.set(r.lotCode,r.lotId);lotIds.set(r.lotId,r.lotCode)
 }
 return true
}
const base='/api/v1/strict-origin/epcis',mark='X-Vina-Strict-Workspace',scopeHeader='X-Vina-Workspace-Scope'
const envelope=(r,proof)=>exact(r,['state','operation','scopeKey','policyVersion','groupId','screenPath','orgId','data'])&&r.state==='VERIFIED'&&r.operation==='READ'&&
 r.groupId==='trace'&&r.screenPath==='/epcis'&&typeof r.scopeKey==='string'&&/^[a-f0-9]{64}$/.test(r.scopeKey)&&Number.isSafeInteger(r.policyVersion)&&r.policyVersion>=1&&guid(r.orgId)&&(proof?r.data===null:r.data&&typeof r.data==='object')
const same=(a,b)=>a.scopeKey===b.scopeKey&&a.policyVersion===b.policyVersion&&a.orgId===b.orgId&&a.groupId===b.groupId&&a.screenPath===b.screenPath
const need=(signal,current)=>{if(signal?.aborted||!current())throw Error('Màn hình hoặc phiên đã đổi.')}
async function get(p,signal,fetcher,scope=null){
 const headers={Accept:'application/json',[mark]:'1'};if(scope)headers[scopeHeader]=scope
 const r=await fetcher(p,{method:'GET',credentials:'same-origin',cache:'no-store',redirect:'error',signal,_vcRefreshRetried:true,headers})
 if(!r.ok)throw Error('Chưa xác minh quyền hoặc nguồn (HTTP '+r.status+').')
 const data=await r.json();if(!envelope(data,p===base+'/proof'))throw Error('Biên nhận quyền màn hình không hợp lệ.');return data
}
export async function readStrictEpcis(f,signal,fetcher=fetch,expected=null,current=()=>true){
 if(!validEpcisFilter(f))throw Error('Bộ lọc sự kiện chưa hợp lệ.')
 need(signal,current);const pre=await get(base+'/proof',signal,fetcher)
 need(signal,current);if(expected&&(!freshOriginView(expected)||pre.scopeKey!==expected.scope||pre.orgId!==expected.orgId||pre.policyVersion!==expected.policyVersion))throw Error('Phiên hoặc quyền đã đổi.')
 const window=lease(),d=await get(base+'/list?'+new URLSearchParams({page:String(f.page),lotCode:f.lotCode,step:f.step}),signal,fetcher,pre.scopeKey)
 need(signal,current);if(!freshOriginView(window)||!same(pre,d)||!exactEpcisList(d.data,pre.orgId,f))throw Error('Nguồn sự kiện hoặc lô không khớp.')
 const post=await get(base+'/proof',signal,fetcher);need(signal,current)
 if(!freshOriginView(window)||!same(pre,post))throw Error('Quyền hoặc hạn hiển thị đã đổi.')
 return{data:d.data,scope:post.scopeKey,orgId:post.orgId,policyVersion:post.policyVersion,...window}
}
