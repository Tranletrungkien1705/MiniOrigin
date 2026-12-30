import React,{useEffect,useMemo,useRef,useState} from 'react'
import {useLocation,useNavigate} from 'react-router-dom'
import {useVinaPageExport} from '../vinacore-ui/index.js'
import {freshOriginView,remainingOriginView} from './origin-strict-record-model.mjs'
import {EP_STEPS,blankEpcisFilter,captureEpcisOwner,epcisOwnerCurrent,validEpcisFilter,readStrictEpcis} from './origin-strict-epcis-model.mjs'
import './origin-strict-record.css'
import './origin-strict-epcis.css'
const shown=x=>x===null||x===undefined?'Chưa rõ':String(x)
const stamp=x=>shown(x).replace('T',' · ')
function Inspector({r,clear}){return <aside className="osr-inspector" data-testid="origin-epcis-inspector" aria-label="Metadata sự kiện">
 <header><h2>{r?'Sự kiện nguồn · ID '+r.id:'Metadata sự kiện'}</h2>{r&&<button type="button" onClick={clear}>Bỏ chọn</button>}</header>
 {r?<dl>{[['ID sự kiện',r.id],['Mã lô khớp trong tổ chức',r.lotCode],['ID lô khớp',r.lotId],['BizStep lưu',shown(r.step)],['Số thứ tự lưu (không xác nhận chuỗi)',shown(r.sequence)],['Thời điểm sự kiện lưu',stamp(r.eventTime)],['Tạo lúc lưu',stamp(r.createdAt)]].map(([k,v])=><div key={k}><dt>{k}</dt><dd>{shown(v)}</dd></div>)}</dl>:<p>Chọn sự kiện để xác minh lại ID sự kiện và lô cùng tổ chức. Không đọc dữ liệu ngoài phạm vi.</p>}
 <p>Chỉ là giá trị lưu. Không xác nhận chuỗi SHA, chữ ký, chất lượng, trạng thái vật lý hoặc thủ tục hải quan.</p><button type="button" disabled>Ghi / xuất / kiểm chuỗi · Giữ</button>
 </aside>}
function Rows({items,selected,busy,choose}){return <div className="osr-table-clip"><table className="osr-table oep-table" data-no-row-detail="true">
 <thead><tr><th scope="col">Thời điểm lưu</th><th scope="col">Mã lô / ID</th><th scope="col">BizStep / thứ tự lưu</th><th scope="col">Sự kiện</th></tr></thead>
 <tbody>{items.map(r=><tr key={r.id} className={r.id===selected?.id?'is-selected':''} data-testid={'origin-epcis-'+r.id}>
 <td data-label="Thời điểm"><strong>{stamp(r.eventTime)}</strong><small>Sự kiện ID {r.id}</small></td><td data-label="Lô khớp">{r.lotCode}<small>ID {r.lotId}</small></td>
 <td data-label="Bước / thứ tự">{shown(r.step)}<small>{r.sequence===null?'Thứ tự chưa rõ':'Thứ tự lưu: '+r.sequence}</small></td>
 <td data-label="Sự kiện"><button type="button" aria-label={'Xem sự kiện '+r.id} aria-pressed={r.id===selected?.id} disabled={busy} onClick={()=>choose(r)}>Xem nguồn</button></td></tr>)}</tbody></table></div>}
export default function OriginStrictEpcisScreen(){
 useVinaPageExport(null)
 const loc=useLocation(),nav=useNavigate(),urlOwner=useMemo(()=>captureEpcisOwner(loc),[loc.key,loc.pathname,loc.search,loc.hash])
 const routeValid=!!urlOwner
 const [draft,setDraft]=useState(''),[filter,setFilter]=useState(blankEpcisFilter),[run,setRun]=useState(0),[invalid,setInvalid]=useState(null)
 const [state,setState]=useState({kind:'checking'}),[selected,setSelected]=useState(null),[choosing,setChoosing]=useState(null)
 const controller=useRef(null),ownerRef=useRef(null),intent=useRef(null),owner=loc.key+':'+JSON.stringify(filter)+':'+run;ownerRef.current=owner
 const current=()=>ownerRef.current===owner&&epcisOwnerCurrent(urlOwner)
 function clear(){intent.current=null;setChoosing(null);setSelected(null)}
 function hold(msg,p=owner){if(ownerRef.current!==p)return;controller.current?.abort();clear();setState({kind:'held',owner:p,msg})}
 useEffect(()=>{
  if(!routeValid)return
  if(invalid){hold(invalid,owner);return}
  const abort=new AbortController();controller.current=abort;clear();setState({kind:'checking',owner})
  const invalidate=()=>hold('Phiên hoặc quyền có thể đã đổi. Xác minh lại.',owner),visibility=()=>{if(document.hidden)invalidate()},restored=e=>{if(e.persisted)invalidate()}
  const events=['storage','vina:auth-changed','vinacore:rbac-updated','focus','pagehide'];events.forEach(e=>addEventListener(e,invalidate));document.addEventListener('visibilitychange',visibility);addEventListener('pageshow',restored)
  const poll=setInterval(()=>{if(!current()){clearInterval(poll);invalidate()}},500)
  let channel;try{if('BroadcastChannel'in window){channel=new BroadcastChannel('vc-rbac-sync');channel.onmessage=invalidate}}catch{}
  readStrictEpcis(filter,abort.signal,fetch,null,current).then(result=>{if(!abort.signal.aborted&&current()&&freshOriginView(result))setState({kind:'ready',owner,result})},e=>{if(!abort.signal.aborted&&ownerRef.current===owner)hold(e.message,owner)})
  return()=>{abort.abort();clearInterval(poll);events.forEach(e=>removeEventListener(e,invalidate));document.removeEventListener('visibilitychange',visibility);removeEventListener('pageshow',restored);channel?.close()}
 },[owner,routeValid])
 const view=state.kind==='ready'&&state.owner===owner?state.result:null
 useEffect(()=>{if(!view)return;const expire=()=>{if(!current()||!freshOriginView(view))hold('Hết hạn hiển thị đã kiểm. Xác minh lại.',owner)};const t=setTimeout(expire,remainingOriginView(view)),p=setInterval(expire,500);return()=>{clearTimeout(t);clearInterval(p)}},[view,owner])
 const ready=routeValid&&!invalid&&!!view&&current()&&freshOriginView(view),data=ready?view.data:null,checking=routeValid&&!invalid&&current()&&(state.owner!==owner||state.kind==='checking'),busy=choosing!==null
 function apply(f){if(!current())return hold('Màn hình đã đổi.');controller.current?.abort();clear();if(!validEpcisFilter(f)){setInvalid('Bộ lọc chưa hợp lệ.');setRun(v=>v+1);return}setInvalid(null);setFilter(f);setDraft(f.lotCode);setRun(v=>v+1)}
 function submit(e){e.preventDefault();apply({...filter,page:1,lotCode:draft.trim()})}
 function page(n){if(ready&&!busy&&current()&&freshOriginView(view)&&n>=1&&n<=10000)apply({...filter,page:n})}
 async function choose(r){
  if(!ready||busy||!current()||!freshOriginView(view)||intent.current||!controller.current||controller.current.signal.aborted)return
  const signal=controller.current.signal,token={id:r.id};intent.current=token;setSelected(null);setChoosing(r.id)
  try{const fresh=await readStrictEpcis(filter,signal,fetch,view,current);if(signal.aborted||!current()||!freshOriginView(fresh)||intent.current!==token)return
   const x=fresh.data.items.find(x=>x.id===r.id&&x.orgId===r.orgId&&x.lotId===r.lotId&&x.lotCode===r.lotCode)
   if(!x)return hold('ID sự kiện hoặc lô không còn khớp.')
   clear();setSelected(x);setState({kind:'ready',owner,result:fresh})
  }catch(e){if(!signal.aborted&&ownerRef.current===owner&&intent.current===token)hold(e.message)}
 }
 return <div className="osr-shell"><header className="osr-bar"><div className="osr-mark" aria-hidden="true">O</div><div><strong>MiniOrigin</strong><small>Nhật ký sự kiện · Chỉ đọc</small></div><span className="osr-tag" role="status">{ready?'XEM · Đã kiểm':checking?'Đang kiểm':'Chưa mở'}</span></header>
 <main className="osr-main"><section className="osr-record" data-testid="origin-strict-epcis-workspace" data-no-row-detail="true">
 <header className="osr-head"><div><p>EPCIS / SỰ KIỆN NGUỒN</p><h1>{routeValid?'Nhật ký sự kiện lưu':'Màn hình đang giữ'}</h1><small>{ready?'Tổ chức đã kiểm: '+view.orgId:'Tổ chức: chưa xác minh'}</small></div><div><button type="button" disabled>Ghi · Giữ</button><button type="button" disabled>Xuất · Giữ</button></div></header>
 <p className="osr-note">Chỉ sự kiện có lô FK khớp cùng tổ chức. Sắp theo thời điểm lưu, không xác nhận hoàn tất công đoạn hay tính toàn vẹn chuỗi. Không đọc GLN, người thực hiện, ghi chú, KDE, hash, số lượng hoặc chất lượng.</p>
 <nav className="osr-nav"><button type="button" onClick={()=>nav('/lots')}>Danh sách lô</button><button type="button" onClick={()=>nav('/co-certificates')}>Danh sách C/O</button><button type="button" onClick={()=>nav('/customs')}>Tờ khai hải quan</button><button type="button" aria-pressed="true" onClick={()=>nav('/epcis')}>Nhật ký sự kiện</button></nav>
 {routeValid&&<><div className="oep-steps" aria-label="BizStep lưu">{[['','Tất cả'],...EP_STEPS.map(s=>[s,s])].map(([s,label])=><button key={s} type="button" aria-pressed={filter.step===s} disabled={busy} onClick={()=>apply({...filter,page:1,step:s})}>{label}</button>)}</div>
 <form className="osr-filter oep-filter" onSubmit={submit}><label>Mã lô nguồn chính xác<input value={draft} maxLength={100} onChange={e=>setDraft(e.target.value)} disabled={busy} placeholder="Trống: không lọc"/></label><button type="submit" disabled={busy}>Tra cứu</button></form></>}
 <div className="osr-ledger"><span><strong>{ready?data.total:'—'}</strong><small>{ready?'Sự kiện có lô khớp · Trang '+data.page:'Chưa xác minh nguồn'}</small></span><span>{ready?'Chính sách '+view.policyVersion:'Kiểm quyền trước khi đọc'}</span><button type="button" disabled={!routeValid||checking||!!invalid||busy} onClick={()=>{if(current())setRun(v=>v+1);else hold('Màn hình đã đổi.')}}>Xác minh lại</button></div>
 <div className="osr-stage">{ready?<div className="osr-workspace"><div>{data.items.length?<Rows items={data.items} selected={selected} busy={busy} choose={choose}/>:<div className="osr-empty" role="status">{data.total===0?'Không có sự kiện có lô khớp bộ lọc đã đọc.':'Trang ngoài nguồn hiện tại.'}{data.total>0&&<button type="button" onClick={()=>page(1)}>Về trang 1</button>}</div>}</div><Inspector r={selected} clear={clear}/></div>:<div className="osr-locked" data-testid="origin-epcis-overlay" role={checking?'status':'alert'}><h2>{checking?'Đang xác minh':'Sự kiện đang giữ'}</h2><p>{routeValid?(checking?'Kiểm phiên, tổ chức và quyền màn hình.':invalid||state.msg||'Chưa xác minh nguồn.'):'Đường dẫn, tham số hoặc chủ màn hình chưa khớp. Không đọc thay thế.'}</p></div>}</div>
 <footer className="osr-foot"><span>{ready?'Hiển thị '+data.items.length+' / '+data.total+' sự kiện có lô khớp':'Chưa đọc sự kiện'}</span><div><button type="button" disabled={!ready||data.page<=1||busy} onClick={()=>page(data.page-1)}>Trang trước</button><button type="button" disabled={!ready||data.total<=data.page*25||data.page>=10000||busy} onClick={()=>page(data.page+1)}>Trang sau</button></div></footer>
 </section></main></div>
}
