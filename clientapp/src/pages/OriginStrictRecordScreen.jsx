import React,{useEffect,useMemo,useRef,useState} from 'react'
import {useLocation,useNavigate} from 'react-router-dom'
import {blankOriginFilter,key,readOriginRecords,selectionState,statuses,captureOriginOwner,originOwnerCurrent,freshOriginView,remainingOriginView,validOriginFilter} from './origin-strict-record-model.mjs'
import {useVinaPageExport} from '../vinacore-ui/index.js'
import './origin-strict-record.css'
const shown=v=>v===null||v===undefined||v===''?'Chưa rõ':typeof v==='boolean'?v?'Có (lưu)':'Không (lưu)':String(v)
const recorded=v=>v===null?'Chưa rõ':shown(v).replace('T',' · ')
const labels={customs:'Tờ khai hải quan · Hồ sơ lưu',lot:'Lô sản xuất',co:'Hồ sơ C/O'}
const stateLabels={Cleared:'Cleared',PendingCO:'PendingCO',Overdue:'Overdue',Open:'Mở',Shipped:'Xuất',Sold:'Bán',Recalled:'Thu hồi',Draft:'Nháp',QcPending:'Chờ QC',Quarantined:'Cách ly',Released:'Giải phóng',HsCodeVerified:'HS đã ghi kiểm',RvcCalculated:'RVC đã ghi tính',Approved:'Duyệt',Issued:'Cấp',Rejected:'Từ chối',Revoked:'Thu hồi'}
const status=v=>v===null?'Chưa rõ':(stateLabels[v]||v)+' (lưu)'
const channel=v=>v===null?'Chưa rõ':({Green:'Xanh',Yellow:'Vàng',Red:'Đỏ'}[v]||v)+' (lưu)'
function Record({kind,row,inline,clear}){return <aside className="osr-inspector" data-testid="origin-strict-record-inspector" aria-label="Hồ sơ nguồn">
 <header><h2>{row?labels[kind]+' · '+row.code:'Hồ sơ nguồn'}</h2>{inline&&row&&<button type="button" onClick={clear}>Bỏ chọn</button>}</header>
 {row?<><dl>{(kind==='customs'?[['ID nguồn',row.id],['Mã tờ khai nguồn',row.code],['Luồng lưu (không xác nhận phân luồng hiện tại)',channel(row.channel)],['Tình trạng C/O lưu (không kết luận đã nộp)',status(row.status)],['Đăng ký lúc lưu',recorded(row.createdAt)],['Mốc hạn lưu (không phải hạn pháp lý)',recorded(row.dueAt)],['Mốc ghi hoàn tất lưu',recorded(row.clearedAt)],['C/O khớp ID + mã cùng tổ chức',row.coLink?row.coLink.code+' · ID '+row.coLink.id:'Chưa xác minh']]:[['ID nguồn',row.id],['Mã nguồn',row.code],['Tên sản phẩm lưu',row.productName],['Mã HS lưu (chưa kiểm pháp lý)',row.hsCode],['Trạng thái lưu',status(row.status)],['Tạo lúc lưu',recorded(row.createdAt)],...(kind==='lot'?[['Mã batch lưu',row.batchNumber],['Cờ thu hồi cha lưu',row.parentRecallFlag]]:[['Form lưu',row.formType],['FTA lưu',row.ftaCode],['Nước đến lưu',row.destinationCountry],['Lô khớp ID + mã cùng tổ chức',row.lotLink?row.lotLink.code+' · ID '+row.lotLink.id:'Chưa xác minh'],['Kiểm lúc lưu',recorded(row.verifiedAt)],['Duyệt lúc lưu',recorded(row.approvedAt)],['Cấp lúc lưu',recorded(row.issuedAt)]])]).map(([k,v])=><div key={k}><dt>{k}</dt><dd>{shown(v)}</dd></div>)}</dl><p>Đây là giá trị lưu, có thể gồm mặc định lịch sử. Không xác nhận UID, chất lượng, PSR/FTA, RVC, thuế, trạng thái pháp lý hoặc điều kiện cấp C/O.</p></>:<p>Chọn một ID và mã nguồn để xác minh mới. Không dùng bản ghi đầu tiên.</p>}
 <button type="button" disabled>Ghi / duyệt / xuất chính thức · Giữ</button>
 </aside>}
function Rows({kind,items,selected,choosing,choose}){return <div className="osr-table-clip"><table className="osr-table" data-no-row-detail="true"><thead><tr><th scope="col">Mã hồ sơ</th><th scope="col">{kind==='customs'?'Luồng lưu':'Tên sản phẩm lưu'}</th><th scope="col">Trạng thái lưu</th><th scope="col">Hồ sơ nguồn</th></tr></thead><tbody>{items.map(r=><tr key={r.id} data-testid={'origin-strict-'+kind+'-'+r.id} className={selected?.id===r.id?'is-selected':''}><td data-label="Mã hồ sơ"><strong>{r.code}</strong><small>ID {r.id}</small></td><td data-label={kind==='customs'?'Luồng lưu':'Sản phẩm lưu'}>{kind==='customs'?channel(r.channel):shown(r.productName)}</td><td data-label="Trạng thái">{status(r.status)}</td><td data-label="Hồ sơ"><button type="button" aria-label={'Mở hồ sơ '+r.code} disabled={choosing!==null||kind==='lot'&&r.code.toLowerCase()==='new'} onClick={()=>choose(r)}>{choosing===r.id?'Đang kiểm…':kind==='lot'?'Mở hồ sơ':'Xem nguồn'}</button></td></tr>)}</tbody></table></div>}
export default function OriginStrictRecordScreen({route}){
 useVinaPageExport(null)
 const loc=useLocation(),nav=useNavigate(),kind=route.kind||'lot',detail=route.mode==='detail',expected=detail?selectionState(loc.state,route.code):null
 const urlOwner=useMemo(()=>captureOriginOwner(loc),[loc.key,loc.pathname,loc.search,loc.hash])
 const routeValid=route.mode!=='held'&&!!urlOwner&&expected!==false
 const initial=()=>detail?{page:1,code:route.code,status:''}:blankOriginFilter()
 const [draft,setDraft]=useState(initial),[filter,setFilter]=useState(initial),[run,setRun]=useState(0),[invalid,setInvalid]=useState(null)
 const [state,setState]=useState({kind:'checking'}),[selected,setSelected]=useState(null),[choosing,setChoosing]=useState(null)
 const controller=useRef(null),owner=loc.key+':'+loc.pathname+loc.search+':'+JSON.stringify(filter)+':'+run,ownerRef=useRef(null),intentRef=useRef(null);ownerRef.current=owner
 const current=()=>ownerRef.current===owner&&originOwnerCurrent(urlOwner)
 function clear(){intentRef.current=null;setSelected(null);setChoosing(null)}
 function hold(message,current=owner){if(ownerRef.current!==current)return;controller.current?.abort();clear();setState({kind:'held',owner:current,message})}
 useEffect(()=>{
  if(!routeValid)return
  if(invalid){controller.current=null;hold(invalid,owner);return}
  const abort=new AbortController();controller.current=abort;clear();setState({kind:'checking',owner})
  const invalidate=()=>hold('Phiên hoặc quyền hồ sơ có thể đã đổi. Xác minh lại.',owner),visibility=()=>{if(document.hidden)invalidate()}
  const events=['storage','vina:auth-changed','vinacore:rbac-updated','focus','pagehide'];events.forEach(e=>addEventListener(e,invalidate));document.addEventListener('visibilitychange',visibility)
  const restored=e=>{if(e.persisted)invalidate()};addEventListener('pageshow',restored)
  let timer;timer=setInterval(()=>{if(!current()){clearInterval(timer);invalidate()}},500)
  let channel;try{if('BroadcastChannel'in window){channel=new BroadcastChannel('vc-rbac-sync');channel.onmessage=invalidate}}catch{}
  readOriginRecords(kind,filter,abort.signal,fetch,expected,detail,current).then(result=>{if(!abort.signal.aborted&&current()&&freshOriginView(result))setState({kind:'ready',owner,result})},e=>{if(!abort.signal.aborted&&ownerRef.current===owner)hold(e.message,owner)})
  return()=>{abort.abort();clearInterval(timer);removeEventListener('pageshow',restored);events.forEach(e=>removeEventListener(e,invalidate));document.removeEventListener('visibilitychange',visibility);channel?.close()}
 },[owner,routeValid])
 const view=state.kind==='ready'&&state.owner===owner?state.result:null
 useEffect(()=>{if(!view||!routeValid)return;const expire=()=>{if(!current()||!freshOriginView(view))hold('Hết hạn hiển thị đã kiểm. Xác minh lại.',owner)};const t=setTimeout(expire,remainingOriginView(view)),poll=setInterval(expire,500);return()=>{clearTimeout(t);clearInterval(poll)}},[owner,view,routeValid])
 const ready=routeValid&&!invalid&&state.kind==='ready'&&state.owner===owner&&current()&&freshOriginView(state.result),checking=routeValid&&!invalid&&(state.owner!==owner||state.kind==='checking'),result=ready?state.result:null,data=result?.data
 function submit(e){e.preventDefault();if(!current()){hold('Màn hình đã đổi. Xác minh lại.');return}const f={page:1,code:draft.code.trim(),status:draft.status};if(!validOriginFilter(kind,f)){controller.current?.abort();clear();setInvalid('Bộ lọc mã hồ sơ chưa hợp lệ.');setRun(v=>v+1);return}setInvalid(null);setDraft(f);setFilter(f);setRun(v=>v+1)}
 function page(n){if(!ready||!current()||!freshOriginView(result)||choosing!==null||!Number.isSafeInteger(n)||n<1||n>10000)return;setFilter(f=>({...f,page:n}));setRun(v=>v+1)}
 async function choose(row){
  if(!ready||!current()||!freshOriginView(result)||intentRef.current||!controller.current||controller.current.signal.aborted)return
  const signal=controller.current.signal,intent={id:row.id};intentRef.current=intent;setChoosing(row.id);setSelected(null)
  try{const fresh=await readOriginRecords(kind,filter,signal,fetch,result,false,current);if(signal.aborted||!current()||!freshOriginView(fresh)||intentRef.current!==intent)return
   const r=fresh.data.items.find(x=>x.id===row.id&&x.orgId===row.orgId&&x.code===row.code)
   if(!r){hold('Khóa ID hoặc mã hồ sơ đã đổi. Xác minh lại.');return}
   intentRef.current=null;setChoosing(null)
   if(kind==='lot'){if(!key(r.code)||r.code.toLowerCase()==='new'){hold('Mã nguồn trùng đường dẫn tạo. Giữ hồ sơ.');return}
    nav('/lots/'+encodeURIComponent(r.code),{state:{strictOriginSelection:{scope:fresh.scope,orgId:fresh.orgId,policyVersion:fresh.policyVersion,id:r.id,code:r.code}}});return}
   setSelected(r);setState({kind:'ready',owner,result:fresh})
  }catch(e){if(!signal.aborted&&ownerRef.current===owner&&intentRef.current===intent)hold(e.message)}
 }
 return <div className="osr-shell"><header className="osr-bar"><div className="osr-mark" aria-hidden="true">O</div><div><strong>MiniOrigin</strong><small>Hồ sơ nguồn · Chỉ đọc</small></div><span className="osr-tag" role="status">{ready?'XEM · Đã kiểm':checking?'Đang kiểm':'Chưa mở'}</span></header>
 <main className="osr-main"><section className="osr-record" data-testid="origin-strict-record-workspace" data-no-row-detail="true">
 <header className="osr-head"><div><p>XUẤT XỨ / HỒ SƠ NGUỒN</p><h1>{routeValid?(detail?'Hồ sơ '+labels[kind]:labels[kind]):'Màn hình đang giữ'}</h1><small>{ready?'Tổ chức đã kiểm: '+result.orgId:'Tổ chức: chưa xác minh'}</small></div><div><button type="button" disabled>Ghi · Giữ</button><button type="button" disabled>Xuất · Giữ</button></div></header>
 <p className="osr-note">{kind==='customs'?'Luồng, tình trạng C/O và mốc hạn là giá trị lưu, có thể là mặc định lịch sử; không xác nhận VNACCS thông quan, nghĩa vụ thuế hay thời hạn pháp lý. ':''}Chỉ đọc mã, tên, trạng thái và mốc lưu. Không đọc số lượng, giá, FOB, RVC, thuế, người duyệt hoặc ghi chú. Không kết luận đủ điều kiện FTA/C/O. Dữ liệu tự ẩn sau tối đa 60 giây.</p>
 <div className="osr-nav"><button type="button" aria-pressed={kind==='lot'&&!detail} onClick={()=>nav('/lots')}>Danh sách lô</button><button type="button" aria-pressed={kind==='co'} onClick={()=>nav('/co-certificates')}>Danh sách C/O</button><button type="button" aria-pressed={kind==='customs'} onClick={()=>nav('/customs')}>Tờ khai hải quan</button><button type="button" onClick={()=>nav('/epcis')}>Nhật ký sự kiện</button>{detail&&<button type="button" onClick={()=>nav('/lots')}>Về danh sách</button>}</div>
 {routeValid&&!detail&&<form className="osr-filter" onSubmit={submit}><label>Mã hồ sơ chính xác<input maxLength={100} value={draft.code} onChange={e=>setDraft(d=>({...d,code:e.target.value}))} placeholder="Trống: không lọc" disabled={choosing!==null}/></label><label>Trạng thái lưu<select value={draft.status} onChange={e=>setDraft(d=>({...d,status:e.target.value}))} disabled={choosing!==null}><option value="">Tất cả</option>{statuses[kind].map(s=><option key={s} value={s}>{stateLabels[s]||s}</option>)}</select></label><button type="submit" disabled={choosing!==null}>Tra cứu</button></form>}
 <div className="osr-ledger"><span><strong>{ready?data.total:'—'}</strong><small>{ready?'Bản ghi nguồn · Trang '+data.page:'Chưa xác minh nguồn'}</small></span><span>{ready?'Chính sách '+result.policyVersion:'Kiểm quyền trước khi đọc'}</span><button type="button" disabled={!routeValid||checking||!!invalid||choosing!==null} onClick={()=>{if(current())setRun(v=>v+1);else hold('Màn hình đã đổi. Xác minh lại.')}}>Xác minh lại</button></div>
 <div className="osr-stage">{ready?(detail?<Record kind={kind} row={data.items[0]}/>:<div className="osr-workspace"><div>{data.items.length?<Rows kind={kind} items={data.items} selected={selected} choosing={choosing} choose={choose}/>:<div className="osr-empty" role="status">{data.total===0?'Không có hồ sơ khớp bộ lọc đã đọc.':'Trang ngoài nguồn hiện tại.'}{data.total>0&&<button type="button" onClick={()=>page(1)}>Về trang 1</button>}</div>}</div><Record kind={kind} row={selected} inline clear={clear}/></div>):<div className="osr-locked" data-testid="origin-strict-record-overlay" role={checking?'status':'alert'}><h2>{checking?'Đang xác minh quyền đọc':'Hồ sơ đang được giữ'}</h2><p>{!routeValid?'Đường dẫn, trạng thái chọn hoặc quyền alias /co chưa được chứng minh. Không đọc dữ liệu thay thế.':checking?'Kiểm phiên MiniSSO, tổ chức hoạt động và chính sách màn hình.':invalid||state.message||'Chưa xác minh quyền đọc.'}</p></div>}</div>
 <footer className="osr-foot"><span>{ready?'Hiển thị '+data.items.length+' / '+data.total+' bản ghi nguồn':'Chưa đọc hồ sơ'}</span>{!detail&&<div><button type="button" disabled={!ready||data.page<=1||choosing!==null} onClick={()=>ready&&page(data.page-1)}>Trang trước</button><button type="button" disabled={!ready||data.total<=data.page*data.pageSize||data.page>=10000||choosing!==null} onClick={()=>ready&&page(data.page+1)}>Trang sau</button></div>}</footer>
 </section></main></div>
}

