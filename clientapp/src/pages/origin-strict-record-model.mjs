export const ORIGIN_VIEW_TTL_MS=60000
export const statuses={lot:['Open','Shipped','Sold','Recalled','Draft','QcPending','Quarantined','Released'],co:['Draft','HsCodeVerified','RvcCalculated','Approved','Issued','Rejected','Revoked'],customs:['Cleared','PendingCO','Overdue']}
export const screens={lot:'/lots',co:'/co-certificates',customs:'/customs'}
const invalidSegment=x=>!x||/[\\/%\u0000-\u001f\u007f-\u009f]/.test(x)
export const key=x=>typeof x==='string'&&x.length>0&&x.length<=100&&x===x.trim()&&!invalidSegment(x)
function classify(path){
 const raw=String(path||'/').replace(/\/+$/,'').split('/')
 if(raw[0]!==''||raw.length<2)return{mode:'legacy'}
 let first;try{first=decodeURIComponent(raw[1])}catch{return{mode:'held'}}
 if(invalidSegment(first))return{mode:'held'}
 const family=first.toLowerCase()
 if(!['lots','co-certificates','co','customs'].includes(family))return{mode:'legacy'}
 let parts;try{parts=raw.slice(1).map(x=>decodeURIComponent(x))}catch{return{mode:'held'}}
 if(parts.some(invalidSegment))return{mode:'held'}
 if(family==='co')return{mode:'held'} // alias /co/* is not a registered descendant of /co-certificates.
 if(family==='co-certificates'||family==='customs')return parts.length===1?{mode:'list',kind:family==='customs'?'customs':'co'}:{mode:'held'}
 if(parts.length===1)return{mode:'list',kind:'lot'}
 return parts.length===2&&key(parts[1])&&parts[1].toLowerCase()!=='new'?{mode:'detail',kind:'lot',code:parts[1]}:{mode:'held'}
}
export function strictOriginRoute(path,livePath=path){
 const a=classify(path),b=classify(livePath)
 return a.mode===b.mode&&a.kind===b.kind&&a.code===b.code?a:{mode:'held'}
}
// Capture browser raw owner once per router navigation, not when a stale URL is silently changed.
export function captureOriginOwner(loc,browser=window){
 const w=browser.location,key=browser.history.state?.key||'default';
 if(!loc||loc.key!==key||loc.search!==w.search||loc.hash!==w.hash||w.search||w.hash)return null;
 const mode=strictOriginRoute(loc.pathname,w.pathname).mode;
 return mode==='list'||mode==='detail'?Object.freeze({pathname:w.pathname,search:w.search,hash:w.hash,key}):null;
}
export function originOwnerCurrent(owner,browser=window,doc=browser.document){
 const w=browser.location;return !!owner&&!doc?.hidden&&owner.pathname===w.pathname&&owner.search===w.search&&owner.hash===w.hash&&owner.key===(browser.history.state?.key||'default');
}
const viewWindow=()=>{const startedAt=Date.now(),startedMono=performance.now();return{startedAt,expiresAt:startedAt+ORIGIN_VIEW_TTL_MS,startedMono,expiresMono:startedMono+ORIGIN_VIEW_TTL_MS}};
export function freshOriginView(v,wall=Date.now(),mono=performance.now()){
 return !!v&&Number.isFinite(wall)&&Number.isFinite(mono)&&Number.isSafeInteger(v.startedAt)&&v.expiresAt===v.startedAt+ORIGIN_VIEW_TTL_MS&&Number.isFinite(v.startedMono)&&v.expiresMono===v.startedMono+ORIGIN_VIEW_TTL_MS&&wall>=v.startedAt&&wall<v.expiresAt&&mono>=v.startedMono&&mono<v.expiresMono;
}
export const remainingOriginView=v=>freshOriginView(v)?Math.max(0,Math.min(v.expiresAt-Date.now(),v.expiresMono-performance.now())):0
const requireOwner=(signal,current)=>{if(signal?.aborted||!current())throw Error('Phiên hoặc màn hình đã đổi.')};
const orgGuid=x=>typeof x==='string'&&/^[a-f0-9]{8}(-[a-f0-9]{4}){3}-[a-f0-9]{12}$/i.test(x)&&x!=='00000000-0000-0000-0000-000000000000'
const display=x=>x===null||typeof x==='string'&&x.length>0&&x.length<=150&&x===x.trim()&&!/[\u0000-\u001f\u007f-\u009f]/.test(x)
const id=x=>Number.isSafeInteger(x)&&x>0&&x<=2147483647
const exact=(x,ks)=>x&&typeof x==='object'&&!Array.isArray(x)&&Object.keys(x).length===ks.length&&ks.every(k=>Object.hasOwn(x,k))
const date=x=>typeof x==='string'&&/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d{1,7})?(?:Z|[+-]\d{2}:\d{2})?$/.test(x)&&Number(x.slice(11,13))<24&&Number(x.slice(14,16))<60&&Number(x.slice(17,19))<60&&Number.isFinite(Date.parse(x))&&new Date(x.slice(0,10)+'T00:00:00Z').toISOString().slice(0,10)===x.slice(0,10)
const optDate=x=>x===null||date(x)
const rowKeys={lot:['id','orgId','code','batchNumber','productName','hsCode','status','parentRecallFlag','createdAt'],co:['id','orgId','code','formType','ftaCode','destinationCountry','productName','hsCode','status','verifiedAt','approvedAt','issuedAt','createdAt','lotLink'],customs:['id','orgId','code','channel','status','createdAt','dueAt','clearedAt','coLink']}
export const blankOriginFilter=()=>({page:1,code:'',status:''})
export function validOriginFilter(kind,f){return Object.hasOwn(screens,kind)&&exact(f,['page','code','status'])&&Number.isSafeInteger(f.page)&&f.page>=1&&f.page<=10000&&(f.code===''||key(f.code))&&(f.status===''||statuses[kind].includes(f.status))}
export function exactOriginList(d,kind,org,f){
 if(!orgGuid(org)||!validOriginFilter(kind,f)||!exact(d,['orgId','kind','page','pageSize','total','filters','items'])||d.orgId!==org||d.kind!==kind||d.page!==f.page||d.pageSize!==25||
  !Number.isSafeInteger(d.total)||d.total<0||d.total>2147483647||!exact(d.filters,['code','status'])||d.filters.code!==f.code||d.filters.status!==f.status||
  !Array.isArray(d.items)||d.items.length!==Math.max(0,Math.min(25,d.total-(f.page-1)*25)))return false
 const ids=new Set(),codes=new Set()
 for(const x of d.items){
  if(!exact(x,rowKeys[kind])||!id(x.id)||x.orgId!==org||!key(x.code)||(kind!=='customs'&&(!display(x.productName)||!display(x.hsCode)))||![null,...statuses[kind]].includes(x.status)||!date(x.createdAt)||
     f.code!==''&&x.code!==f.code||f.status!==''&&x.status!==f.status||ids.has(x.id)||codes.has(x.code))return false
  if(kind==='lot'){if(!display(x.batchNumber)||typeof x.parentRecallFlag!=='boolean')return false}
  else if(kind==='customs'){if(![null,'Green','Yellow','Red'].includes(x.channel)||![x.dueAt,x.clearedAt].every(optDate)||x.coLink!==null&&(!exact(x.coLink,['id','code'])||!id(x.coLink.id)||!key(x.coLink.code)))return false}
  else if(![x.formType,x.ftaCode,x.destinationCountry].every(display)||![x.verifiedAt,x.approvedAt,x.issuedAt].every(optDate)||
    x.lotLink!==null&&(!exact(x.lotLink,['id','code'])||!id(x.lotLink.id)||!key(x.lotLink.code)))return false
  ids.add(x.id);codes.add(x.code)
 }
 return true
}
const mark='X-Vina-Strict-Workspace',scope='X-Vina-Workspace-Scope'
const envelope=(r,kind,proof)=>exact(r,['state','operation','scopeKey','policyVersion','groupId','screenPath','orgId','data'])&&r.state==='VERIFIED'&&r.operation==='READ'&&r.groupId==='ops'&&r.screenPath===screens[kind]&&typeof r.scopeKey==='string'&&/^[a-f0-9]{64}$/.test(r.scopeKey)&&Number.isSafeInteger(r.policyVersion)&&r.policyVersion>=1&&orgGuid(r.orgId)&&(proof?r.data===null:r.data&&typeof r.data==='object')
const same=(a,b)=>a.scopeKey===b.scopeKey&&a.policyVersion===b.policyVersion&&a.orgId===b.orgId&&a.groupId===b.groupId&&a.screenPath===b.screenPath
async function get(path,kind,signal,fetcher,expected=null){
 const headers={Accept:'application/json',[mark]:'1'};if(expected)headers[scope]=expected
 const r=await fetcher(path,{method:'GET',credentials:'same-origin',cache:'no-store',redirect:'error',signal,_vcRefreshRetried:true,headers})
 if(!r.ok)throw Error('Chưa xác minh quyền đọc nguồn hồ sơ (HTTP '+r.status+').')
 const d=await r.json();if(!envelope(d,kind,path.endsWith('/proof')))throw Error('Biên nhận quyền màn hình không hợp lệ.');return d
}
export function selectionState(state,code){
 if(state==null)return null
 if(!exact(state,['strictOriginSelection']))return false
 const s=state.strictOriginSelection
 return exact(s,['scope','orgId','policyVersion','id','code'])&&typeof s.scope==='string'&&/^[a-f0-9]{64}$/.test(s.scope)&&orgGuid(s.orgId)&&Number.isSafeInteger(s.policyVersion)&&s.policyVersion>=1&&id(s.id)&&key(s.code)&&s.code===code?s:false
}
export async function readOriginRecords(kind,f,signal,fetcher=fetch,expected=null,detail=false,current=()=>true){
 if(!validOriginFilter(kind,f)||detail&&(kind!=='lot'||!key(f.code)||f.page!==1||f.status!==''))throw Error('Bộ lọc hoặc khóa hồ sơ chưa hợp lệ.')
 requireOwner(signal,current);const base='/api/v1/strict-origin/'+kind,pre=await get(base+'/proof',kind,signal,fetcher)
 requireOwner(signal,current);if(expected&&(Object.hasOwn(expected,'expiresAt')&&!freshOriginView(expected)||pre.scopeKey!==expected.scope||pre.orgId!==expected.orgId||pre.policyVersion!==expected.policyVersion))throw Error('Phiên hoặc quyền hồ sơ đã đổi. Chọn lại.')
 const deadline=viewWindow(),d=await get(base+'/list?'+new URLSearchParams({page:String(f.page),code:f.code,status:f.status}),kind,signal,fetcher,pre.scopeKey)
 requireOwner(signal,current);if(!freshOriginView(deadline)||!same(pre,d)||!exactOriginList(d.data,kind,pre.orgId,f)||detail&&(d.data.total!==1||d.data.items.length!==1||expected&&d.data.items[0].id!==expected.id))throw Error('Hồ sơ hoặc khóa nguồn không khớp.')
 const post=await get(base+'/proof',kind,signal,fetcher)
 requireOwner(signal,current);if(!freshOriginView(deadline)||!same(pre,post))throw Error('Quyền màn hình hoặc tổ chức đã đổi. Không dùng dữ liệu cũ.')
 return{data:d.data,orgId:post.orgId,policyVersion:post.policyVersion,scope:post.scopeKey,...deadline}
}

