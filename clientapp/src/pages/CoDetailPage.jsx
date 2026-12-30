import React, { useCallback, useEffect, useRef, useState } from 'react'
import { Link, useNavigate, useParams, useSearchParams } from 'react-router-dom'
import { fmtDate, fmtDateTime } from '../api'
import { validKey,lookupExact,exactOwner,listRows,linkedCustoms,settledRows,usdFob,currencyKnown,percentKnown,originKind,rvcPreview,usdKnown as fmtUsd,ORIGIN_HOLD,LOCAL_NOTICE,originRead } from './origin-workspace-model.mjs'
import './origin-workspace.css'
import { Badge, Field, Flash, Icon } from '../components/Ui'
import { useVinaPageExport } from '../vinacore-ui/index.js'

export default function CoDetailPage(){const {coNumber}=useParams();const [sp]=useSearchParams();if(coNumber!==undefined&&!validKey(coNumber))return <main className="origin-workspace"><div className="card" role="alert">Mã C/O không hợp lệ.</div></main>;return <CoWorkspace key={(coNumber||'new')+'|'+(sp.get('lotId')||'')+'|'+(sp.get('lotCode')||'')+'|'+(sp.get('expectedId')||'')}/>}
function CoWorkspace(){
  useVinaPageExport(null)
  const { coNumber } = useParams()
  const [searchParams] = useSearchParams()
  const navigate = useNavigate()
  const isNew=!coNumber

  const [tab, setTab] = useState('rvc') // rvc | customs | ecosys
  const [c, setC] = useState(null)
  const [lots, setLots] = useState([])
  const [customsRows, setCustomsRows] = useState([])
  const [customsKnown,setCustomsKnown]=useState(false),[bomKnown,setBomKnown]=useState(false),[lotLink,setLotLink]=useState(null)
  const [bomItems, setBomItems] = useState([])
  const [loading, setLoading] = useState(true)
  const busy=false;const [held,setHeld]=useState(false);const pending=useRef({n:0,abort:null})
  const [msg, setMsg] = useState(null)

  // Create form state
  const [createForm, setCreateForm] = useState({
    formType: '',
    ftaCode: '',
    lotId: '',
    lotCode: '',
    productName: '',
    hsCode: '',
    destinationCountry: '',
    fobTotalValue: '',
    vnmTotalValue: '',
    vomTotalValue: ''
  })

  // Workflow states for existing C/O
  const [hsInput, setHsInput] = useState('')
  const [rvc, setRvc] = useState({ fob:'',vnm:'',vom:'',criterion:'' })
  const [actor, setActor] = useState('')
  const [rejectReason, setRejectReason] = useState('')
  const [dossier, setDossier] = useState({
    commercialInvoice: false,
    packingList: false,
    billOfLading: false,
    bomRvcTable: false,
    supplierDeclaration: false,
    processFlowchart: false
  })
  const [xmlContent, setXmlContent] = useState('')
  const [xmlLoading, setXmlLoading] = useState(false)

  const clear=useCallback(()=>{pending.current.abort?.abort();pending.current={n:pending.current.n+1,abort:null};setC(null);setLots([]);setCustomsRows([]);setCustomsKnown(false);setBomItems([]);setBomKnown(false);setLotLink(null);setHsInput('');setActor('');setRejectReason('');setRvc({fob:'',vnm:'',vom:'',criterion:''});setDossier({commercialInvoice:false,packingList:false,billOfLading:false,bomRvcTable:false,supplierDeclaration:false,processFlowchart:false});setXmlContent('');setXmlLoading(false);setCreateForm({formType:'',ftaCode:'',lotId:'',lotCode:'',productName:'',hsCode:'',destinationCountry:'',fobTotalValue:'',vnmTotalValue:'',vomTotalValue:''});setMsg(null)},[]);
  const qLotId=searchParams.get('lotId'), qLotCode=searchParams.get('lotCode'), expectedId=searchParams.get('expectedId');
  const loadExisting=useCallback(async()=>{clear();setHeld(false);setLoading(true);const abort=new AbortController(),n=pending.current.n;pending.current.abort=abort;const current=()=>!abort.signal.aborted&&n===pending.current.n;const read=(p,q)=>originRead(p,q,abort.signal);try{if(isNew){const list=listRows(await read('/lots'));if(!current())return;setLots(list);const lot=qLotId&&validKey(qLotCode)?list.filter(x=>String(x.id)===qLotId&&x.code===qLotCode):[];if(lot.length===1) setCreateForm(prev=>({...prev,lotId:lot[0].id,lotCode:lot[0].code,productName:lot[0].productName,hsCode:lot[0].hsCode||'',fobTotalValue:usdFob(lot[0])??''}));}else{const rows=listRows(await read('/co-certificates',{q:coNumber}));if(!current())return;const id=lookupExact('co',coNumber,rows)?.id;if(expectedId!==null&&String(id)!==expectedId)throw Error('Liên kết C/O không đúng ID và mã.');if(!Number.isSafeInteger(id)||id<=0)throw Error('Chưa nhận được đúng một hồ sơ C/O khớp mã.');const d=await read('/co-certificates/'+id);if(!current())return;if(!exactOwner('co',coNumber,id,d))throw Error('Nguồn trả về không khớp C/O đang mở.');setC(d);setHsInput(d.hsCode||'');setRvc({fob:'',vnm:'',vom:'',criterion:''});try{const dj=JSON.parse(d.dossierChecklistJson||'{}');setDossier({commercialInvoice:dj.commercialInvoice===true,packingList:dj.packingList===true,billOfLading:dj.billOfLading===true,bomRvcTable:dj.bomRvcTable===true,supplierDeclaration:dj.supplierDeclaration===true,processFlowchart:dj.processFlowchart===true})}catch{}const jobs=[read('/customs',{q:d.coNumber})];jobs.push(Number.isSafeInteger(d.productId)&&d.productId>0?read('/products/'+d.productId+'/bom'):Promise.resolve(null));jobs.push(Number.isSafeInteger(d.lotId)&&d.lotId>0&&validKey(d.lotCode)?read('/lots/'+d.lotId):Promise.resolve(null));const result=await Promise.allSettled(jobs);if(!current())return;const customs=settledRows(result[0]),bom=settledRows(result[1]),lot=result[2].status==='fulfilled'?result[2].value:null;setCustomsKnown(customs!==null);setCustomsRows(customs?linkedCustoms(d,customs):[]);setBomKnown(bom!==null);setBomItems(bom||[]);setLotLink(lot&&exactOwner('lot',d.lotCode,d.lotId,lot)?lot:null);if(!customs||!bom||!lot||!exactOwner('lot',d.lotCode,d.lotId,lot))setMsg({ok:false,text:'Một số dữ liệu liên kết chưa tải được; không kết luận thiếu.'});}}catch(e){if(current())setMsg({ok:false,text:e.message})}finally{if(current())setLoading(false)}},[clear,isNew,coNumber,qLotId,qLotCode,expectedId]);
  useEffect(()=>{loadExisting();const invalidate=()=>{clear();setHeld(true);setLoading(false)};const storage=e=>{if(e.key===null||e.key?.startsWith('vc_')||e.key?.startsWith('miniorigin'))invalidate()};const visible=()=>{if(document.visibilityState==='hidden')invalidate()};window.addEventListener('vina:auth-changed',invalidate);window.addEventListener('storage',storage);document.addEventListener('visibilitychange',visible);return()=>{pending.current.abort?.abort();pending.current.n++;window.removeEventListener('vina:auth-changed',invalidate);window.removeEventListener('storage',storage);document.removeEventListener('visibilitychange',visible)}},[loadExisting,clear]);
  function pickLot(lotId){const rows=lots.filter(x=>String(x.id)===String(lotId));const lot=rows.length===1?rows[0]:null;setCreateForm(prev=>({...prev,lotId:lot?.id??'',lotCode:lot?.code??'',productName:lot?.productName??'',hsCode:lot?.hsCode??'',fobTotalValue:lot?usdFob(lot)??'':'',vnmTotalValue:'',vomTotalValue:''}))}
  const hold=()=>setMsg({ok:false,text:ORIGIN_HOLD});const handleCreate=hold,runAction=hold,loadXml=hold;
  if(held)return <main className="origin-workspace"><div className="card ow-state" role="alert"><h2>Phiên có thể đã thay đổi</h2><p>Hồ sơ cũ đã ẩn.</p><button className="btn ghost" onClick={loadExisting}>Kiểm tra lại</button></div></main>;
  const steps=['Nháp','HS ghi nhận','RVC ghi nhận','Duyệt ghi nhận','Cấp ghi nhận']
  const curIdx = c ? (c.status <= 4 ? c.status : 1) : 0
  const previewRvc=rvcPreview(rvc.fob,rvc.vnm,rvc.criterion);

  return (
    <div className="origin-workspace" data-testid="co-detail-page">
      <div className="card" style={{ padding: '14px 18px', marginBottom: 14 }}>
        <div className="row" style={{ justifyContent: 'space-between', gap: 10 }}>
          <div className="row" style={{ gap: 10 }}>
            <button type="button" className="btn ghost sm" onClick={() => navigate('/co-certificates')}>
              ← Danh sách Hồ sơ C/O
            </button>
            <div>
              <div className="row" style={{ gap: 8 }}>
                <h1 className="card-title" style={{ fontSize: 19 }}>
                  {isNew ? 'Lập Hồ sơ Chứng nhận Xuất xứ C/O mới' : `Hồ sơ C/O ${c?.coNumber || coNumber}`}
                </h1>
                {c && <Badge text={`${c.formType} · ${c.ftaCode}`} css="primary" />}
                {c && <Badge text={c.statusText} css={c.statusCss} />}
              </div>
              <div className="muted" style={{ fontSize: 12, marginTop: 2 }}>
                {isNew
                  ? 'Chuẩn bị nháp C/O; chưa xác minh quy tắc xuất xứ hoặc cấp hồ sơ.'
                  : (c ? `Lô ${c.lotCode} · ${c.productName} · Thị trường: ${c.destinationCountry}` : 'Đang nạp hồ sơ C/O…')}
              </div>
            </div>
          </div>

          {isNew ? (
            <button type="button" className="btn sm" disabled title={ORIGIN_HOLD} onClick={handleCreate}>
              <Icon name="plus" size={14} /> {busy ? 'Đang khởi tạo…' : 'Khởi tạo hồ sơ C/O'}
            </button>
          ) : c && (
            <div className="row" style={{ gap: 6 }}>
              <button type="button" className="btn ghost sm" onClick={() => setTab('ecosys')}>
                <Icon name="file" size={14} /> XML ECOSYS
              </button>
              <button type="button" className="btn ghost sm" disabled title={ORIGIN_HOLD} onClick={hold}>
                <Icon name="printer" size={14} /> Hồ sơ PDF
              </button>
              <button type="button" className="btn sm" disabled title={ORIGIN_HOLD} onClick={hold}>
                <Icon name="printer" size={14} /> In C/O PDF
              </button>
            </div>
          )}
        </div>
      </div>

      <div className="ow-hold"><strong>Hồ sơ C/O · giá trị khai báo nội bộ</strong><p>{ORIGIN_HOLD}</p><p>{LOCAL_NOTICE}</p><p>Không mặc định ngưỡng RVC 40% cho mọi FTA; cần PSR/HS, kỳ áp dụng và hồ sơ đầy đủ.</p></div><Flash msg={msg} />

      {isNew ? (
        <div className="card">
          <h2 className="card-title" style={{ marginBottom: 14 }}>Thông tin Hồ sơ C/O Form E / Form D / RCEP / EVFTA</h2>
          <div className="form-grid">
            <Field label="Chọn Lô sản xuất (tự điền thông tin)">
              <select value={createForm.lotId} onChange={e => pickLot(e.target.value)}>
                <option value="">— Nhập thủ công / chọn lô —</option>
                {lots.map(l => <option key={l.id} value={l.id}>{l.code} — {l.productName}</option>)}
              </select>
            </Field>
            <Field label="Form C/O & Hiệp định FTA">
              <select value={createForm.formType} onChange={e => {
                const ft = e.target.value
                const fta = ft === 'Form D' ? 'ATIGA' : ft === 'Form RCEP' ? 'RCEP' : ft==='EUR.1 / REX'?'EVFTA':ft==='Form E'?'ACFTA':''
                setCreateForm({ ...createForm, formType: ft, ftaCode: fta })
              }}>
                <option value="">— Chọn mẫu hồ sơ —</option><option value="Form E">Form E (ACFTA)</option>
                <option value="Form D">Form D (ATIGA)</option>
                <option value="Form RCEP">Form RCEP</option>
                <option value="EUR.1 / REX">EUR.1 (EVFTA)</option>
              </select>
            </Field>
            <Field label="Tên sản phẩm *">
              <input value={createForm.productName} onChange={e => setCreateForm({ ...createForm, productName: e.target.value })} placeholder="VD: Đèn LED bàn học thông minh" />
            </Field>
            <Field label="Mã lô sản xuất">
              <input value={createForm.lotCode} onChange={e => setCreateForm({ ...createForm, lotCode: e.target.value })} placeholder="VD: GAO-ST25-2026-A" />
            </Field>
            <Field label="Mã HS Code (6-8 chữ số)">
              <input placeholder="VD: 9405.21.90" value={createForm.hsCode} onChange={e => setCreateForm({ ...createForm, hsCode: e.target.value })} />
            </Field>
            <Field label="Thị trường nhập khẩu">
              <input placeholder="VD: CN, SG, JP, EU" value={createForm.destinationCountry} onChange={e => setCreateForm({ ...createForm, destinationCountry: e.target.value })} />
            </Field>
            <Field label="Tổng giá trị FOB (USD)">
              <input type="number" step="0.01" value={createForm.fobTotalValue} onChange={e => setCreateForm({ ...createForm, fobTotalValue: e.target.value })} />
            </Field>
            <Field label="VNM dự kiến (USD)">
              <input type="number" step="0.01" value={createForm.vnmTotalValue} onChange={e => setCreateForm({ ...createForm, vnmTotalValue: e.target.value })} />
            </Field>
            <Field label="VOM nội địa (USD)">
              <input type="number" step="0.01" value={createForm.vomTotalValue} onChange={e => setCreateForm({ ...createForm, vomTotalValue: e.target.value })} />
            </Field>
          </div>
        </div>
      ) : loading ? (
        <div className="card muted" style={{ padding: 28, textAlign: 'center' }}>Đang nạp hồ sơ C/O, bảng RVC &amp; tờ khai hải quan…</div>
      ) : !c ? (
        <div className="card" style={{ padding: 28, textAlign: 'center' }}>
          <div className="muted">Không tìm thấy hồ sơ C/O "{coNumber}".</div>
          <button type="button" className="btn sm" style={{ marginTop: 12 }} onClick={() => navigate('/co-certificates')}>Quay lại danh sách C/O</button>
        </div>
      ) : (
        <>
          {c.rejectionReason && <div className="flash err">Lý do từ chối / thu hồi: {c.rejectionReason}</div>}

          <div className="card" style={{ padding: '14px 18px', marginBottom: 14 }}>
            <div className="stepper" style={{ marginBottom: 0 }}>
              {steps.map((lbl, idx) => (
                <div key={lbl} className={`step-node ${c.status > idx && c.status <= 4 ? 'done' : curIdx === idx ? 'active' : ''}`}>
                  <div className="step-dot">{c.status > idx && c.status <= 4 ? '✓' : idx + 1}</div>
                  <span className="step-label">{lbl}</span>
                  {idx < steps.length - 1 && <div className="step-line" />}
                </div>
              ))}
            </div>
          </div>

          <div className="kpi-grid">
            <div className="kpi">
              <div className="kpi-label">Tổng giá trị FOB</div>
              <div className="kpi-val tnum">{fmtUsd(c.fobTotalValue)}</div>
              <div className="kpi-sub"><span>HS: <b className="mono">{c.hsCode || '—'}</b></span><span>{c.criterionUsed}</span></div>
            </div>
            <div className="kpi">
              <div className="kpi-label">VNM / VOM (USD)</div>
              <div className="kpi-val tnum" style={{ fontSize: 19 }}>{fmtUsd(c.vnmTotalValue)} / {fmtUsd(c.vomTotalValue)}</div>
              <div className="kpi-sub"><span>NVL không xuất xứ / nội địa</span></div>
            </div>
            <div className="kpi">
              <div className="kpi-label">RVC đã ghi trong hồ sơ (chưa kiểm định)</div>
              <div className="kpi-val tnum">{percentKnown(c.calculatedRvcPct)}</div>
              <div className="kpi-sub"><span>Mốc đã ghi: {percentKnown(c.rvcThresholdPct)}; không xác nhận đạt PSR</span></div>
            </div>
            <div className="kpi">
              <div className="kpi-label">Số thuế lưu trong hồ sơ (chưa kiểm định)</div>
              <div className="kpi-val tnum" style={{ color: 'var(--muted)' }}>{fmtUsd(c.dutySavedAmount)}</div>
              <div className="kpi-sub"><span>MFN đã ghi {percentKnown(c.mfnDutyRatePct)} / FTA đã ghi {percentKnown(c.ftaDutyRatePct)}</span></div>
            </div>
          </div>

          {/* 3 Full-Width Tabs */}
          <div className="tabs ow-tabs" role="tablist">
            <button type="button" role="tab" aria-selected={tab === 'rvc'} className={`tab-btn ${tab === 'rvc' ? 'active' : ''}`} onClick={() => setTab('rvc')}>
              1. Tính toán RVC/VNM/VOM &amp; BOM xuất xứ
            </button>
            <button type="button" role="tab" aria-selected={tab === 'customs'} className={`tab-btn ${tab === 'customs' ? 'active' : ''}`} onClick={() => setTab('customs')}>
              2. Tờ khai Hải quan &amp; Chứng từ ({customsKnown?customsRows.length:'—'})
            </button>
            <button type="button" role="tab" aria-selected={tab === 'ecosys'} className={`tab-btn ${tab === 'ecosys' ? 'active' : ''}`} onClick={() => setTab('ecosys')}>
              3. XML ECOSYS &amp; Phê duyệt
            </button>
          </div>

          {/* TAB 1: RVC / VNM / VOM & BOM XUẤT XỨ */}
          {tab === 'rvc' && (
            <>
              <div className="card">
                <div className="card-header">
                  <div>
                    <h2 className="card-title">Bước 1: Xác minh HS Code &amp; Biểu thuế ưu đãi FTA</h2>
                    <div className="muted">Kiểm tra mã HS 6-8 chữ số đối chiếu PSR ({c.ftaCode})</div>
                  </div>
                  {lotLink && <Link to={'/lots/'+encodeURIComponent(lotLink.code)+'?expectedId='+lotLink.id} className="btn ghost xs">Mở Lô {c.lotCode} →</Link>}
                </div>
                <div className="row" style={{ alignItems: 'flex-end' }}>
                  <Field label="Mã HS Code (tối thiểu 6 chữ số)">
                    <input value={hsInput} onChange={e => setHsInput(e.target.value)} placeholder="VD: 9405.21.90" />
                  </Field>
                  <Field label="Chuyên viên xác minh">
                    <input value={actor} onChange={e => setActor(e.target.value)} placeholder="Chuyên viên XNK" />
                  </Field>
                  <button type="button" className="btn sm" disabled title={ORIGIN_HOLD} onClick={hold}>
                    Xác minh HS Code
                  </button>
                </div>
                {c.verifiedBy && <div className="muted" style={{ marginTop: 8 }}>Đã xác minh bởi: <strong>{c.verifiedBy}</strong> ({fmtDateTime(c.verifiedAt)})</div>}
              </div>

              <div className="card">
                <div className="card-header">
                  <div>
                    <h2 className="card-title">Bước 2: Minh họa số học với FOB và VNM (không áp chung mọi FTA)</h2>
                    <div className="muted">Cập nhật FOB, VNM (nguyên liệu nhập khẩu không xuất xứ), VOM (nguyên liệu có xuất xứ)</div>
                  </div>
                  <div className="tnum" style={{ fontSize: 14 }}>
                    Dự tính Build-Down: <strong style={{ color: 'var(--muted)' }}>{previewRvc===null?'—':previewRvc+'%'}</strong>
                    <span className="muted"> Chỉ số học theo dữ liệu tự nhập; không kết luận đủ điều kiện.</span>
                  </div>
                </div>
                <div className="form-grid">
                  <Field label="Tổng giá trị FOB (USD)">
                    <input type="number" step="0.01" value={rvc.fob} onChange={e => setRvc({ ...rvc, fob: e.target.value })} />
                  </Field>
                  <Field label="VNM - NVL không xuất xứ (USD)">
                    <input type="number" step="0.01" value={rvc.vnm} onChange={e => setRvc({ ...rvc, vnm: e.target.value })} />
                  </Field>
                  <Field label="VOM - NVL có xuất xứ (USD)">
                    <input type="number" step="0.01" value={rvc.vom} onChange={e => setRvc({ ...rvc, vom: e.target.value })} />
                  </Field>
                  <Field label="Tiêu chí xuất xứ (PSR)">
                    <select value={rvc.criterion} onChange={e => setRvc({ ...rvc, criterion: e.target.value })}>
                      <option value="">Chọn cơ sở tính</option><option value="RVC">RVC – minh họa với FOB (không dùng cho mọi FTA)</option>
                      <option value="WO">WO (Xuất xứ thuần túy)</option>
                      <option value="CTC">CTC / CTH (Chuyển đổi mã HS)</option>
                    </select>
                  </Field>
                </div>
                <div className="row" style={{ justifyContent: 'flex-end', marginTop: 12 }}>
                  <button
                    type="button"
                    className="btn sm"
                    disabled title={ORIGIN_HOLD}
                    onClick={hold}
                  >
                    Tính &amp; Lưu RVC
                  </button>
                </div>
              </div>

              <div className="card">
                <div className="card-header">
                  <div>
                    <h2 className="card-title">Bảng kê Định mức BOM Xuất xứ ({bomKnown?bomItems.length:'—'} cấu phần)</h2>
                    <div className="muted">Đối chiếu nguyên liệu nội địa (VOM) &amp; nhập khẩu (VNM) phục vụ giải trình PSR</div>
                  </div>
                  <Link to="/rvc-simulator" className="btn ghost xs">Mở Mô phỏng RVC đa FTA →</Link>
                </div>
                <div className="table-wrap">
                  <table>
                    <thead><tr><th>Nguyên vật liệu</th><th>Mã HS</th><th>Xuất xứ</th><th>Phân loại</th><th className="right">Giá trị / tiền tệ</th></tr></thead>
                    <tbody>
                      {bomItems.map((b, i) => (
                        <tr key={b.id || i}>
                          <td><b>{b.componentName || '—'}</b></td>
                          <td className="mono">{b.componentHsCode || '—'}</td>
                          <td><span className="pill">{b.originCountryCode || '—'}</span></td>
                          <td><Badge text={originKind(b.isOriginating)} css="neutral" /></td>
                          <td className="right tnum">{currencyKnown(b.unitCost,b.currency)}</td>
                        </tr>
                      ))}
                      {bomItems.length === 0 && (
                        <tr><td colSpan={5} className="muted center" style={{ padding: 18 }}>{bomKnown?"Không có dòng BOM trong nguồn trả về.":"Chưa xác minh danh sách BOM; không kết luận không tồn tại."}</td></tr>
                      )}
                    </tbody>
                  </table>
                </div>
              </div>
            </>
          )}

          {/* TAB 2: TỜ KHAI HẢI QUAN & CHỨNG TỪ */}
          {tab === 'customs' && (
            <>
              <div className="card">
                <div className="card-header">
                  <div>
                    <h2 className="card-title">Bộ chứng từ Kiểm định Xuất xứ (Dossier · Lưu trữ 5 năm theo NĐ 31/2018)</h2>
                    <div className="muted">Tích đủ bộ chứng từ để sinh mã băm SHA-256 Verification Hash chống chỉnh sửa</div>
                  </div>
                  {c.verificationHash && <span className="pill mono">Hash: {c.verificationHash}</span>}
                </div>
                <div className="form-grid" style={{ marginBottom: 14 }}>
                  {[
                    ['commercialInvoice', 'Hóa đơn thương mại (Commercial Invoice)'],
                    ['packingList', 'Phiếu đóng gói (Packing List)'],
                    ['billOfLading', 'Vận đơn đường biển / hàng không (B/L / AWB)'],
                    ['bomRvcTable', 'Bảng kê BOM & Chiết tính RVC'],
                    ['supplierDeclaration', 'Cam kết xuất xứ Nhà cung cấp (LTSD)'],
                    ['processFlowchart', 'Sơ đồ quy trình sản xuất & gia công']
                  ].map(([k, lbl]) => (
                    <label key={k} style={{ display: 'flex', alignItems: 'center', gap: 8, margin: 0, padding: '8px 10px', background: 'var(--surface-subtle)', borderRadius: 8, border: '1px solid var(--border)' }}>
                      <input type="checkbox" checked={!!dossier[k]} onChange={e => setDossier({ ...dossier, [k]: e.target.checked })} />
                      <span>{lbl}</span>
                    </label>
                  ))}
                </div>
                <button type="button" className="btn sm" disabled title={ORIGIN_HOLD} onClick={hold}>
                  Lưu Bộ chứng từ &amp; Cập nhật Verification Hash
                </button>
              </div>

              <div className="card">
                <div className="card-header">
                  <div>
                    <h2 className="card-title">Tờ khai Hải quan VNACCS liên kết ({customsKnown?customsRows.length:'—'})</h2>
                    <div className="muted">Theo dõi phân luồng Xanh/Vàng/Đỏ và hạn thanh khoản nợ C/O 30 ngày</div>
                  </div>
                  <Link to="/customs" className="btn ghost xs">Quản lý toàn bộ Tờ khai →</Link>
                </div>
                <div className="table-wrap">
                  <table>
                    <thead><tr><th>Số tờ khai VNACCS</th><th>Cửa khẩu / Cảng</th><th>Luồng</th><th>Số C/O</th><th>Hạn nộp C/O</th><th>Trạng thái nợ C/O</th></tr></thead>
                    <tbody>
                      {customsRows.map(x => (
                        <tr key={x.id}>
                          <td className="mono"><b>{x.declNo || '—'}</b></td>
                          <td>{x.portName || '—'}</td>
                          <td><Badge text={x.channelColor === 'Red' ? 'Đỏ' : x.channelColor === 'Yellow' ? 'Vàng' : x.channelColor === 'Green' ? 'Xanh' : (x.channelColor || 'Xanh')} css={x.channelColor === 'Red' || x.channelColor === 'Đỏ' ? 'danger' : x.channelColor === 'Yellow' || x.channelColor === 'Vàng' ? 'warning' : 'success'} /></td>
                          <td className="mono">{x.coNumber || '—'}</td>
                          <td>{fmtDate(x.coDueDate)}</td>
                          <td><Badge text={x.coDebtStatus || 'Chưa rõ'} css={x.coDebtStatus === 'Overdue' ? 'danger' : x.coDebtStatus === 'PendingCO' ? 'warning' : 'neutral'} /></td>
                        </tr>
                      ))}
                      {customsRows.length === 0 && (
                        <tr><td colSpan={6} className="muted center" style={{ padding: 18 }}>{customsKnown?"Không có tờ khai khớp ID và số C/O trong nguồn trả về.":"Chưa xác minh danh sách tờ khai; không kết luận không tồn tại."}</td></tr>
                      )}
                    </tbody>
                  </table>
                </div>
              </div>
            </>
          )}

          {/* TAB 3: XML ECOSYS & PHÊ DUYỆT */}
          {tab === 'ecosys' && (
            <>
              <div className="card" style={{ background: 'var(--brand-soft)', borderColor: 'var(--brand-border)' }}>
                <div className="card-header" style={{ borderBottomColor: 'var(--brand-border)' }}>
                  <div>
                    <h2 className="card-title">Phê duyệt 4 mắt &amp; Cấp số C/O chính thức</h2>
                    <div className="muted">
                      {c.approvedBy ? `Đã phê duyệt bởi ${c.approvedBy} lúc ${fmtDateTime(c.approvedAt)}` : 'Yêu cầu hoàn tất bước Tính đối chiếu quy tắc RVC/PSR hiệu lực để mở khóa phê duyệt.'}
                      {c.issuedAt ? ` · Đã cấp số ${c.coNumber} (${fmtDateTime(c.issuedAt)})` : ''}
                    </div>
                  </div>
                  <Badge text={c.statusText} css={c.statusCss} />
                </div>
                <div className="row" style={{ justifyContent: 'space-between', alignItems: 'flex-end', gap: 12 }}>
                  <div className="row" style={{ gap: 8, flex: 1 }}>
                    <Field label="Người phê duyệt / Cấp C/O">
                      <input value={actor} onChange={e => setActor(e.target.value)} placeholder="VD: Trưởng phòng XNK" />
                    </Field>
                    <button type="button" className="btn warning sm" disabled title={ORIGIN_HOLD} onClick={hold}>
                      Bước 3: Phê duyệt C/O
                    </button>
                    <button type="button" className="btn success sm" disabled title={ORIGIN_HOLD} onClick={hold}>
                      Bước 4: Cấp C/O chính thức
                    </button>
                  </div>
                  {c.status < 5 && (
                    <div className="row" style={{ gap: 6 }}>
                      <input style={{ width: 200 }} placeholder="Lý do từ chối / thu hồi..." value={rejectReason} onChange={e => setRejectReason(e.target.value)} />
                      <button type="button" className="btn danger sm" disabled title={ORIGIN_HOLD} onClick={hold}>
                        {c.status === 4 ? 'Thu hồi C/O' : 'Từ chối'}
                      </button>
                    </div>
                  )}
                </div>
              </div>

              <div className="card">
                <div className="card-header">
                  <div>
                    <h2 className="card-title">Tệp XML ECOSYS Bộ Công Thương — {c.coNumber}</h2>
                    <div className="muted">Chuẩn khai báo điện tử eCoSys / ASEAN Single Window (ASW)</div>
                  </div>
                  <div className="row" style={{ gap: 6 }}>
                    <button type="button" className="btn ghost sm" disabled title={ORIGIN_HOLD} onClick={loadXml}>
                      {xmlLoading ? 'Đang tải…' : 'Làm mới XML'}
                    </button>
                    <button type="button" className="btn ghost sm" disabled title={ORIGIN_HOLD} onClick={hold}>
                      Copy XML
                    </button>
                    <button
                      type="button"
                      className="btn sm"
                      disabled title={ORIGIN_HOLD}
                      onClick={hold}
                    >
                      Tải tệp .xml
                    </button>
                  </div>
                </div>
                {xmlLoading ? (
                  <div className="muted" style={{ padding: 20 }}>Đang sinh tài liệu XML ECOSYS…</div>
                ) : (
                  <pre className="mono" style={{ fontSize: 12, background: '#0f172a', color: '#e2e8f0', padding: 16, borderRadius: 10, overflowX: 'auto', maxHeight: 460, margin: 0 }}>
                    {xmlContent || 'Nhấn "Làm mới XML" để nạp nội dung XML ECOSYS.'}
                  </pre>
                )}
              </div>
            </>
          )}
        </>
      )}
    </div>
  )
}
