import React, { useCallback, useEffect, useRef, useState } from 'react'
import { Link, useNavigate, useParams, useSearchParams } from 'react-router-dom'
import { api, BIZ_STEPS, fmtDate, fmtDateTime, parseKde } from '../api'
import { validKey, lookupExact, exactOwner, listRows, linkedCo, settledRows, deriveFob, currencyKnown, percentKnown, numberKnown as fmtNum, usdKnown as fmtUsd, ORIGIN_HOLD, LOCAL_NOTICE, originRead } from './origin-workspace-model.mjs'
import './origin-workspace.css'
import { Badge, Field, Flash, Icon, QrImg } from '../components/Ui'
import { openVinaMediaZoom, useVinaPageExport } from '../vinacore-ui/index.js'

export default function LotDetailPage(){const {code}=useParams();const [sp]=useSearchParams();if(code!==undefined&&!validKey(code))return <main className="origin-workspace"><div className="card" role="alert">Mã lô không hợp lệ.</div></main>;return <LotWorkspace key={(code||'new')+'|'+(sp.get('expectedId')||'')}/>}
function LotWorkspace(){
  useVinaPageExport(null)
  const { code } = useParams()
  const [routeQuery]=useSearchParams();const expectedId=routeQuery.get('expectedId')
  const navigate = useNavigate()
  const isNew=!code

  const [tab, setTab] = useState('info') // info | epcis | co_qr
  const [l, setL] = useState(null)
  const [glns, setGlns] = useState([])
  const [ctes, setCtes] = useState([])
  const [linkedCos, setLinkedCos] = useState([])
  const [coKnown,setCoKnown]=useState(false)
  const [loading, setLoading] = useState(true)
  const busy=false;const [held,setHeld]=useState(false);const pending=useRef({n:0,abort:null})
  const [msg, setMsg] = useState(null)

  const [form, setForm] = useState({
    code: '',
    batchNumber: '',
    productName: '',
    hsCode: '',
    unit: '',
    quantity: '',
    fobUnitValue: '',
    originGlnId: ''
  })
  const [ev, setEv] = useState({ cteId: '', glnId: '', bizStep: '', operator: '', note: '', kde: {} })
  const [parent, setParent] = useState({ code: '', qty: '' })

    const clear=useCallback(()=>{pending.current.abort?.abort();pending.current={n:pending.current.n+1,abort:null};setL(null);setGlns([]);setCtes([]);setLinkedCos([]);setCoKnown(false);setForm({code:'',batchNumber:'',productName:'',hsCode:'',unit:'',quantity:'',fobUnitValue:'',originGlnId:''});setEv({cteId:'',glnId:'',bizStep:'',operator:'',note:'',kde:{}});setParent({code:'',qty:''});setMsg(null)},[]);
  const loadLot=useCallback(async()=>{clear();setHeld(false);setLoading(true);const abort=new AbortController(),n=pending.current.n;pending.current.abort=abort;const current=()=>!abort.signal.aborted&&n===pending.current.n;const read=(p,q)=>originRead(p,q,abort.signal);try{if(isNew){const r=await read('/glns');if(current())setGlns(listRows(r));}else{const rows=listRows(await read('/lots',{q:code}));if(!current())return;const id=lookupExact('lot',code,rows)?.id;if(expectedId!==null&&String(id)!==expectedId)throw Error('Liên kết lô không đúng ID và mã.');if(!Number.isSafeInteger(id)||id<=0)throw Error('Chưa tìm thấy đúng một lô khớp mã trong dữ liệu nhận được.');const d=await read('/lots/'+id);if(!current())return;if(!exactOwner('lot',code,id,d))throw Error('Nguồn trả về không khớp lô đang mở.');setL(d);setForm({code:d.code,batchNumber:d.batchNumber||'',productName:d.productName||'',hsCode:d.hsCode||'',unit:d.unit||'',quantity:d.quantity??'',fobUnitValue:d.fobUnitValue??'',originGlnId:d.originGlnId??''});const result=await Promise.allSettled([read('/co-certificates',{q:d.code}),read('/glns'),read('/ctes')]);if(!current())return;const [coRows,gRows,cteRows]=result.map(settledRows);setCoKnown(coRows!==null);setLinkedCos(coRows?linkedCo(d,coRows):[]);setGlns(gRows||[]);setCtes(cteRows||[]);if(!coRows||!gRows||!cteRows)setMsg({ok:false,text:'Một số dữ liệu liên kết chưa tải được; không kết luận không tồn tại.'});}}catch(e){if(current())setMsg({ok:false,text:e.message})}finally{if(current())setLoading(false)}},[clear,isNew,code,expectedId]);
  useEffect(()=>{loadLot();const invalidate=()=>{clear();setHeld(true);setLoading(false)};const storage=e=>{if(e.key===null||e.key?.startsWith('vc_')||e.key?.startsWith('miniorigin'))invalidate()};const visible=()=>{if(document.visibilityState==='hidden')invalidate()};window.addEventListener('vina:auth-changed',invalidate);window.addEventListener('storage',storage);document.addEventListener('visibilitychange',visible);return()=>{pending.current.abort?.abort();pending.current.n++;window.removeEventListener('vina:auth-changed',invalidate);window.removeEventListener('storage',storage);document.removeEventListener('visibilitychange',visible)}},[loadLot,clear]);
  const hold=()=>setMsg({ok:false,text:ORIGIN_HOLD});const saveLot=hold,setStatus=hold,addEvent=hold,linkParent=hold;
  if(held)return <main className="origin-workspace"><div className="card ow-state" role="alert"><h2>Phiên có thể đã thay đổi</h2><p>Dữ liệu cũ đã ẩn.</p><button className="btn ghost" onClick={loadLot}>Kiểm tra lại</button></div></main>;
  const cte = ctes.find(c => c.id === Number(ev.cteId))
  const statusSteps = [{ idx: 0, label: 'Đang mở' }, { idx: 1, label: 'Đã xuất' }, { idx: 2, label: 'Đã bán' }]
  const qrUrlText = l ? `${window.location.origin}/trace/${encodeURIComponent(l.code)}` : ''

  return (
    <div className="origin-workspace" data-testid="lot-detail-page">
      <div className="card" style={{ padding: '14px 18px', marginBottom: 14 }}>
        <div className="row" style={{ justifyContent: 'space-between', gap: 10 }}>
          <div className="row" style={{ gap: 10 }}>
            <button type="button" className="btn ghost sm" onClick={() => navigate('/lots')}>
              ← Quản lý Lô sản xuất
            </button>
            <div>
              <div className="row" style={{ gap: 8 }}>
                <h1 className="card-title" style={{ fontSize: 19 }}>
                  {isNew ? 'Chuẩn bị nháp Lô sản xuất' : `Lô sản xuất ${l?.code || code}`}
                </h1>
                {l && <Badge text={l.statusText} css={l.status === 0 ? 'primary' : l.status === 1 ? 'info' : l.status === 2 ? 'success' : 'danger'} />}
              </div>
              <div className="muted" style={{ fontSize: 12, marginTop: 2 }}>
                {isNew
                  ? 'Chuẩn bị dữ liệu lô, GLN, FOB & mã HS; không tạo mã mới trong hệ thống.'
                  : (l ? `${l.productName}${l.hsCode ? ` · HS ${l.hsCode}` : ''} · ${l.origin || 'Chưa gắn GLN'}` : 'Đang nạp thông tin lô…')}
              </div>
            </div>
          </div>

          <div className="row" style={{ gap: 6 }}>
            {!isNew && l && (
              <>
                {l.status !== 1 && l.status !== 3 && <button type="button" className="btn ghost sm" disabled title={ORIGIN_HOLD} onClick={() => setStatus(1)}>Xuất kho</button>}
                {l.status !== 2 && l.status !== 3 && <button type="button" className="btn success sm" disabled title={ORIGIN_HOLD} onClick={() => setStatus(2)}>Hoàn tất bán</button>}
                {l.status !== 3 && <button type="button" className="btn danger sm" disabled title={ORIGIN_HOLD} onClick={() => setStatus(3)}>Thu hồi lô</button>}
                <button type="button" className="btn ghost sm" disabled title={ORIGIN_HOLD} onClick={hold}>
                  <Icon name="printer" size={14} /> PDF (đang giữ)
                </button>
                <button type="button" className="btn sm" onClick={() => navigate(`/trace/${encodeURIComponent(l.code)}`)}>
                  <Icon name="qr" size={14} /> Tra cứu theo mã lô nội bộ
                </button>
              </>
            )}
            {isNew && (
              <button type="button" className="btn sm" disabled title={ORIGIN_HOLD} onClick={saveLot}>
                <Icon name="plus" size={14} /> {busy ? 'Đang tạo…' : 'Lưu lô sản xuất'}
              </button>
            )}
          </div>
        </div>
      </div>

      <div className="ow-hold"><strong>Hồ sơ lô nội bộ · chưa xác minh pháp lý</strong><p>{ORIGIN_HOLD}</p><p>{LOCAL_NOTICE}</p></div><Flash msg={msg} />

      {!isNew && l?.parentRecallFlag && (
        <div className="flash err">CẢNH BÁO PHẢ HỆ: {l.recallReason || 'Lô cha đang ở trạng thái thu hồi!'}</div>
      )}

      {!isNew && !loading && l && (
        <>
          {l.status !== 3 && (
            <div className="card" style={{ padding: '14px 18px', marginBottom: 14 }}>
              <div className="stepper" style={{ marginBottom: 0 }}>
                {statusSteps.map((s, i) => (
                  <div key={s.idx} className={`step-node ${l.status > s.idx ? 'done' : l.status === s.idx ? 'active' : ''}`}>
                    <div className="step-dot">{l.status > s.idx ? '✓' : i + 1}</div>
                    <span className="step-label">{s.label}</span>
                    {i < statusSteps.length - 1 && <div className="step-line" />}
                  </div>
                ))}
              </div>
            </div>
          )}

          <div className="kpi-grid">
            <div className="kpi"><div className="kpi-label">Số lượng lô</div><div className="kpi-val tnum">{fmtNum(l.quantity)} {l.unit}</div><div className="kpi-sub"><span>Batch: {l.batchNumber || '—'}</span></div></div>
            <div className="kpi"><div className="kpi-label">Đơn giá / Tổng FOB</div><div className="kpi-val tnum">{currencyKnown(deriveFob(l),l.currency)}</div><div className="kpi-sub"><span>Đơn giá: {currencyKnown(l.fobUnitValue,l.currency)}/{l.unit}</span></div></div>
            <div className="kpi"><div className="kpi-label">Chuỗi sự kiện EPCIS</div><div className="kpi-val tnum">{(l.events || []).length} sự kiện</div><div className="kpi-sub"><span>Lô cha: {(l.parents || []).length}</span></div></div>
            <div className="kpi"><div className="kpi-label">Hồ sơ C/O liên kết</div><div className="kpi-val tnum">{coKnown?linkedCos.length:'—'}</div><div className="kpi-sub"><span>Ngày tạo: {fmtDate(l.createdAt)}</span></div></div>
          </div>

          <div className="tabs ow-tabs" role="tablist">
            <button type="button" role="tab" aria-selected={tab === 'info'} className={`tab-btn ${tab === 'info' ? 'active' : ''}`} onClick={() => setTab('info')}>
              1. Thông tin Lô
            </button>
            <button type="button" role="tab" aria-selected={tab === 'epcis'} className={`tab-btn ${tab === 'epcis' ? 'active' : ''}`} onClick={() => setTab('epcis')}>
              2. Dòng sự kiện EPCIS &amp; Phả hệ Lô ({(l.events || []).length})
            </button>
            <button type="button" role="tab" aria-selected={tab === 'co_qr'} className={`tab-btn ${tab === 'co_qr' ? 'active' : ''}`} onClick={() => setTab('co_qr')}>
              3. Liên kết C/O &amp; QR ({coKnown?linkedCos.length:'—'})
            </button>
          </div>
        </>
      )}

      {loading ? (
        <div className="card muted" style={{ padding: 28, textAlign: 'center' }}>Đang tải hồ sơ Lô GS1 &amp; sự kiện EPCIS…</div>
      ) : !isNew && !l ? (
        <div className="card" style={{ padding: 28, textAlign: 'center' }}>
          <div className="muted">Không tìm thấy lô sản xuất "{code}".</div>
          <button type="button" className="btn sm" style={{ marginTop: 12 }} onClick={() => navigate('/lots')}>Quay lại danh sách Lô</button>
        </div>
      ) : (
        <>
          {/* TAB 1: THÔNG TIN LÔ (or CREATE) */}
          {(isNew || tab === 'info') && (
            <div className="card">
              <div className="card-header">
                <h2 className="card-title">{isNew ? 'Thông số khởi tạo Lô sản xuất' : `Chỉnh sửa thông tin Lô ${l.code}`}</h2>
                {!isNew && (
                  <button type="button" className="btn sm" disabled title={ORIGIN_HOLD} onClick={saveLot}>
                    {busy ? 'Đang lưu…' : 'Lưu cập nhật Lô'}
                  </button>
                )}
              </div>
              <div className="form-grid">
                <Field label="Mã lô GS1 (để trống = tự sinh)">
                  <input disabled={!isNew} placeholder="VD: GAO-2026-009" value={form.code} onChange={e => setForm({ ...form, code: e.target.value })} />
                </Field>
                <Field label="Số Batch / Sub-lot">
                  <input placeholder="VD: B-202604-A" value={form.batchNumber} onChange={e => setForm({ ...form, batchNumber: e.target.value })} />
                </Field>
                <Field label="Tên sản phẩm *">
                  <input placeholder="VD: Gạo hữu cơ ST25" value={form.productName} onChange={e => setForm({ ...form, productName: e.target.value })} />
                </Field>
                <Field label="Mã HS Code (6-8 số)">
                  <input placeholder="VD: 1006.30.99" value={form.hsCode} onChange={e => setForm({ ...form, hsCode: e.target.value })} />
                </Field>
                <Field label="Số lượng">
                  <input type="number" min="0" value={form.quantity} onChange={e => setForm({ ...form, quantity: e.target.value })} />
                </Field>
                <Field label="Đơn vị tính">
                  <input value={form.unit} onChange={e => setForm({ ...form, unit: e.target.value })} />
                </Field>
                <Field label="Đơn giá FOB (USD)">
                  <input type="number" step="0.01" min="0" value={form.fobUnitValue} onChange={e => setForm({ ...form, fobUnitValue: e.target.value })} />
                </Field>
                <Field label="Địa điểm xuất xứ (GLN)">
                  <select value={form.originGlnId} onChange={e => setForm({ ...form, originGlnId: e.target.value })}>
                    <option value="">— Chọn địa điểm —</option>
                    {glns.map(g => <option key={g.id} value={g.id}>{g.name}</option>)}
                  </select>
                </Field>
              </div>
            </div>
          )}

          {/* TAB 2: DÒNG SỰ KIỆN EPCIS & PHẢ HỆ LÔ */}
          {!isNew && tab === 'epcis' && l && (
            <>
              <div className="card">
                <div className="card-header">
                  <h2 className="card-title">Phả hệ Nguyên liệu đầu vào (Lô cha · {(l.parents || []).length})</h2>
                </div>
                {(l.parents || []).length > 0 ? (
                  <div className="row" style={{ gap: 8, marginBottom: 14 }}>
                    {l.parents.map(p => (
                      <Link key={p.id} to={`/lots/${encodeURIComponent(p.code)}`} className="badge primary mono" style={{ padding: '5px 10px', textDecoration: 'none' }}>
                        {p.code} · {p.productName} →
                      </Link>
                    ))}
                  </div>
                ) : (
                  <div className="muted" style={{ marginBottom: 14 }}>Chưa có lô nguyên liệu cha liên kết (đây là lô gốc hoặc chưa nối phả hệ).</div>
                )}

                <div style={{ background: '#fffbeb', border: '1px solid #fde68a', borderRadius: 10, padding: 14 }}>
                  <div className="row" style={{ alignItems: 'flex-end' }}>
                    <Field label="Liên kết lô nguyên liệu đầu vào (mã lô cha)">
                      <input placeholder="VD: LUA-DT-2026-001" value={parent.code} onChange={e => setParent({ ...parent, code: e.target.value })} />
                    </Field>
                    <Field label="SL tiêu thụ (Mass Balance)">
                      <input type="number" placeholder="Mặc định tự khớp" value={parent.qty} onChange={e => setParent({ ...parent, qty: e.target.value })} />
                    </Field>
                    <button type="button" className="btn warning sm" disabled title={ORIGIN_HOLD} onClick={linkParent}>
                      Liên kết phả hệ
                    </button>
                  </div>
                </div>
              </div>

              <div className="charts-grid">
                <div className="card">
                  <div className="card-header">
                    <h2 className="card-title">Hành trình Sự kiện EPCIS 2.0 ({(l.events || []).length})</h2>
                    <span className="pill">SHA-256 Hash Chain</span>
                  </div>
                  <div className="timeline">
                    {(l.events || []).map((e, i) => (
                      <div key={i} className="tl-item">
                        <div className="tl-dot" />
                        <div className="row" style={{ justifyContent: 'space-between' }}>
                          <div className="row" style={{ gap: 6 }}>
                            <strong>{e.cteName}</strong>
                            {e.bizStep && <span className="badge info">{e.bizStep}</span>}
                          </div>
                          <span className="muted tnum" style={{ fontSize: 11.5 }}>{fmtDateTime(e.eventTime)}</span>
                        </div>
                        <div className="muted" style={{ fontSize: 12 }}>{e.gln || 'Chưa gắn GLN'}{e.operator ? ` · ${e.operator}` : ''}</div>
                        {e.eventHash && <div className="mono muted" style={{ fontSize: 10.5 }}>SHA256: {e.eventHash.slice(0, 22)}…</div>}
                        {parseKde(e.kde).length > 0 && (
                          <div className="row" style={{ gap: 5, marginTop: 4 }}>
                            {parseKde(e.kde).map(([k, v]) => <span key={k} className="pill">{k}: {v}</span>)}
                          </div>
                        )}
                      </div>
                    ))}
                    {(l.events || []).length === 0 && <div className="muted">Chưa có sự kiện nào được ghi cho lô này.</div>}
                  </div>
                </div>

                <div className="card" style={{ background: 'var(--surface-subtle)' }}>
                  <div className="card-header">
                    <h2 className="card-title">Ghi nhận Sự kiện CTE / EPCIS mới</h2>
                  </div>
                  <div className="form-grid">
                    <Field label="Loại sự kiện (CTE) *">
                      <select value={ev.cteId} onChange={e => setEv({ ...ev, cteId: e.target.value, kde: {} })}>
                        <option value="">— Chọn sự kiện —</option>
                        {ctes.map(c => <option key={c.id} value={c.id}>{c.name}</option>)}
                      </select>
                    </Field>
                    <Field label="Bước EPCIS BizStep">
                      <select value={ev.bizStep} onChange={e => setEv({ ...ev, bizStep: e.target.value })}>
                        <option value="">— Tự động theo CTE —</option>
                        {BIZ_STEPS.map(b => <option key={b} value={b}>{b}</option>)}
                      </select>
                    </Field>
                    <Field label="Địa điểm (GLN)">
                      <select value={ev.glnId} onChange={e => setEv({ ...ev, glnId: e.target.value })}>
                        <option value="">— Chọn GLN —</option>
                        {glns.map(g => <option key={g.id} value={g.id}>{g.name}</option>)}
                      </select>
                    </Field>
                    <Field label="Người thực hiện">
                      <input placeholder="VD: QC Cần Thơ" value={ev.operator} onChange={e => setEv({ ...ev, operator: e.target.value })} />
                    </Field>
                  </div>
                  {cte?.kdes?.length > 0 && (
                    <div className="form-grid" style={{ marginTop: 10 }}>
                      {cte.kdes.map(k => (
                        <Field key={k.id} label={`${k.label}${k.required ? ' *' : ''}${k.unit ? ` (${k.unit})` : ''}`}>
                          <input value={ev.kde[k.key] || ''} onChange={e => setEv({ ...ev, kde: { ...ev.kde, [k.key]: e.target.value } })} />
                        </Field>
                      ))}
                    </div>
                  )}
                  <div style={{ marginTop: 14 }}>
                    <button type="button" className="btn sm" onClick={addEvent} disabled title={ORIGIN_HOLD}>
                      <Icon name="plus" size={14} /> Ghi sự kiện (Hash Chain)
                    </button>
                  </div>
                </div>
              </div>
            </>
          )}

          {/* TAB 3: LIÊN KẾT C/O & QR */}
          {!isNew && tab === 'co_qr' && l && (
            <div className="charts-grid" style={{ gridTemplateColumns: 'minmax(0, 1fr) 300px' }}>
              <div className="card">
                <div className="card-header">
                  <div>
                    <h2 className="card-title">Hồ sơ C/O liên kết với Lô {l.code} ({coKnown?linkedCos.length:'—'})</h2>
                    <div className="muted">Danh sách giấy chứng nhận xuất xứ ưu đãi FTA cấp cho lô hàng này</div>
                  </div>
                  <button type="button" className="btn sm" onClick={() => navigate('/co/new?lotId='+l.id+'&lotCode='+encodeURIComponent(l.code))}>
                    <Icon name="plus" size={14} /> Lập C/O cho lô này
                  </button>
                </div>
                <div className="table-wrap">
                  <table>
                    <thead><tr><th>Số C/O</th><th>Form / FTA</th><th className="right">FOB</th><th className="right">RVC đã ghi</th><th>Trạng thái</th><th className="right">Mở</th></tr></thead>
                    <tbody>
                      {linkedCos.map(c => (
                        <tr key={c.id}>
                          <td className="mono"><b>{c.coNumber}</b></td>
                          <td><Badge text={`${c.formType} · ${c.ftaCode}`} css="primary" /></td>
                          <td className="right tnum">{fmtUsd(c.fobTotalValue)}</td>
                          <td className="right tnum" style={{ fontWeight: 700 }}>{percentKnown(c.calculatedRvcPct)}</td>
                          <td><Badge text={c.statusText} css={c.statusCss} /></td>
                          <td className="right"><Link to={'/co/'+encodeURIComponent(c.coNumber)+'?expectedId='+c.id} className="btn ghost xs">Chi tiết C/O →</Link></td>
                        </tr>
                      ))}
                      {linkedCos.length === 0 && (
                        <tr><td colSpan={6} className="muted center" style={{ padding: 20 }}>{coKnown?"Không có C/O khớp cả ID và mã lô trong dữ liệu trả về.":"Chưa xác minh được danh sách C/O; không kết luận không tồn tại."}</td></tr>
                      )}
                    </tbody>
                  </table>
                </div>
              </div>

              <div className="card center" style={{ display: 'flex', flexDirection: 'column', alignItems: 'center', justifyContent: 'center', gap: 10 }}>
                <div style={{ fontSize: 12, fontWeight: 700, color: 'var(--brand)', textTransform: 'uppercase' }}>Tem QR Truy xuất Nguồn gốc</div>
                <div
                  className="qr-box"
                  style={{ cursor: 'zoom-in' }}
                  onClick={() => openVinaMediaZoom({ src: api.qrSvgUrl(qrUrlText), title: `QR đường dẫn tra cứu lô nội bộ ${l.code}`, subtitle: qrUrlText, kind: 'qr', downloadName: `QR-${l.code}.svg` })}
                >
                  <QrImg text={qrUrlText} size={168} />
                </div>
                <div className="mono" style={{ fontSize: 12, fontWeight: 700 }}>{l.code}</div>
                <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap', justifyContent: 'center' }}>
                  <button
                    type="button"
                    className="btn ghost xs"
                    onClick={() => openVinaMediaZoom({ src: api.qrSvgUrl(qrUrlText), title: `Tem QR Lô ${l.code}`, subtitle: qrUrlText, kind: 'qr', downloadName: `QR-${l.code}.svg` })}
                  >
                    Phóng to QR
                  </button>
                  <button type="button" className="btn xs" onClick={() => navigate(`/trace/${encodeURIComponent(l.code)}`)}>
                    Trang Tra cứu ↗
                  </button>
                </div>
              </div>
            </div>
          )}
        </>
      )}
    </div>
  )
}
