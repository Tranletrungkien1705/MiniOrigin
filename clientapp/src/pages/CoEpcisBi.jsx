import React, { useEffect, useState } from 'react'
import { api, fmtDate, fmtDateTime, fmtUsd, CO_STATUSES, BIZ_STEPS, parseKde } from '../api'
import { Icon, Badge, Flash, Field, Modal, Drawer, Pager } from '../components/Ui'

/* ── C/O Form E / Form D Certificate Workflow ────────────────────────────── */
export function CoCertificates() {
  const [data, setData] = useState({ items: [], totalCount: 0, page: 1, pageSize: 15, totalPages: 1 })
  const [allCos, setAllCos] = useState([])
  const [q, setQ] = useState('')
  const [status, setStatus] = useState('')
  const [formType, setFormType] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [selectedId, setSelectedId] = useState(null)
  const [showCreate, setShowCreate] = useState(false)
  const [msg, setMsg] = useState(null)

  const load = async (p = page, ps = pageSize) => {
    const [pg, full] = await Promise.all([
      api.cos({ q, status, formType, page: p, pageSize: ps }),
      api.cos()
    ])
    setData(pg.data)
    setAllCos(full.data)
  }
  useEffect(() => { load(page, pageSize) }, [page, pageSize, status, formType])

  const rows = data.items || []
  const counts = CO_STATUSES.map(st => ({ ...st, count: allCos.filter(c => c.status === st.value).length }))

  const removeCo = async (e, id, num) => {
    e.stopPropagation()
    if (!confirm(`Xóa hồ sơ C/O ${num}?`)) return
    try {
      const r = await api.deleteCo(id)
      setMsg({ ok: true, text: r.data.msg })
      load()
    } catch (err) { setMsg({ ok: false, text: err.message }) }
  }

  return (
    <>
      <Flash msg={msg} />
      <div className="stage-grid">
        {counts.slice(0, 5).map(st => (
          <button key={st.value} type="button"
            className={`stage-pill-card ${status === String(st.value) ? 'active' : ''}`}
            onClick={() => { setStatus(status === String(st.value) ? '' : String(st.value)); setPage(1) }}>
            <div className="muted" style={{ fontSize: 11 }}>{st.label}</div>
            <div style={{ fontSize: 21, fontWeight: 800, marginTop: 2 }} className="tnum">{st.count}</div>
          </button>
        ))}
      </div>

      <div className="card">
        <div className="card-header">
          <div>
            <h1 className="card-title">Quy trình Chứng nhận Xuất xứ C/O (Form E / Form D / RCEP)</h1>
            <div className="muted">Workflow chuẩn: Draft → Xác minh HS Code → Tính RVC (&ge;40%) → Phê duyệt → Cấp số C/O & In PDF</div>
          </div>
          <div className="row" style={{ gap: 8 }}>
            <button type="button" className="btn ghost sm" onClick={() => api.exportTableExcel({
              title: 'Danh sach Ho so C/O Form E / Form D',
              fileName: 'MiniOrigin-CO.xlsx',
              headers: ['Số C/O', 'Form', 'FTA', 'Lô', 'Sản phẩm', 'HS Code', 'FOB ($)', 'VNM ($)', 'RVC %', 'Tiết kiệm thuế ($)', 'Trạng thái'],
              rows: rows.map(c => [c.coNumber, c.formType, c.ftaCode, c.lotCode, c.productName, c.hsCode, c.fobTotalValue, c.vnmTotalValue, c.calculatedRvcPct, c.dutySavedAmount, c.statusText])
            }).catch(e => setMsg({ ok: false, text: e.message }))}>
              <Icon name="file" size={14} /> Xuất Excel (.xlsx)
            </button>
            <button type="button" className="btn ghost sm" onClick={() => api.exportTablePdf({
              title: 'DANH SÁCH CHỨNG NHẬN XUẤT XỨ C/O',
              fileName: 'MiniOrigin-CO.pdf',
              headers: ['Số C/O', 'Form', 'Mã lô', 'HS Code', 'FOB ($)', 'RVC %', 'Tiết kiệm ($)', 'Trạng thái'],
              rows: rows.map(c => [c.coNumber, c.formType, c.lotCode, c.hsCode, fmtUsd(c.fobTotalValue), `${c.calculatedRvcPct}%`, fmtUsd(c.dutySavedAmount), c.statusText])
            }).catch(e => setMsg({ ok: false, text: e.message }))}>
              <Icon name="printer" size={14} /> In / Tải PDF
            </button>
            <button type="button" className="btn sm" onClick={() => setShowCreate(true)}><Icon name="plus" size={14} /> Lập hồ sơ C/O</button>
          </div>
        </div>

        <div className="filter-bar">
          <div className="f-item" style={{ maxWidth: 280 }}>
            <label>Tìm theo số C/O, mã lô, HS Code</label>
            <input placeholder="VD: VN-FE-, GAO-ST25, 9405..." value={q} onChange={e => setQ(e.target.value)} onKeyDown={e => e.key === 'Enter' && (setPage(1), load(1, pageSize))} />
          </div>
          <div className="f-item" style={{ maxWidth: 165 }}>
            <label>Loại Form C/O</label>
            <select value={formType} onChange={e => { setFormType(e.target.value); setPage(1) }}>
              <option value="">— Tất cả Form —</option>
              <option value="Form E">Form E (ACFTA)</option>
              <option value="Form D">Form D (ATIGA)</option>
              <option value="Form RCEP">Form RCEP</option>
              <option value="EUR.1 / REX">EUR.1 (EVFTA)</option>
            </select>
          </div>
          <div className="f-item" style={{ maxWidth: 185 }}>
            <label>Trạng thái quy trình</label>
            <select value={status} onChange={e => { setStatus(e.target.value); setPage(1) }}>
              <option value="">— Tất cả —</option>
              {CO_STATUSES.map(st => <option key={st.value} value={st.value}>{st.label}</option>)}
            </select>
          </div>
          <button type="button" className="btn ghost sm" onClick={() => { setPage(1); load(1, pageSize) }}><Icon name="search" size={14} /> Lọc</button>
        </div>

        <div className="table-wrap">
          <table>
            <thead>
              <tr>
                <th>Số C/O</th><th>Form / FTA</th><th>Mã lô · Sản phẩm</th><th>HS Code</th><th>Nước nhập</th>
                <th className="right">FOB</th><th className="right">RVC (%)</th><th className="right">Tiết kiệm thuế</th><th>Trạng thái</th><th className="right">Thao tác</th>
              </tr>
            </thead>
            <tbody>
              {rows.map(c => (
                <tr key={c.id} className="clickable" onClick={() => setSelectedId(c.id)}>
                  <td className="mono" style={{ fontWeight: 700 }}>{c.coNumber}</td>
                  <td><Badge text={`${c.formType} · ${c.ftaCode}`} css="primary" /></td>
                  <td>
                    <div className="mono" style={{ fontSize: 11.5, fontWeight: 600 }}>{c.lotCode}</div>
                    <div className="muted cell-ellipsis" style={{ maxWidth: 200 }}>{c.productName}</div>
                  </td>
                  <td className="mono">{c.hsCode || '—'}</td>
                  <td className="center"><span className="pill">{c.destinationCountry}</span></td>
                  <td className="right tnum">{fmtUsd(c.fobTotalValue)}</td>
                  <td className="right tnum" style={{ fontWeight: 700, color: c.calculatedRvcPct >= c.rvcThresholdPct ? 'var(--ok)' : c.calculatedRvcPct > 0 ? 'var(--err)' : 'var(--text-muted)' }}>
                    {c.calculatedRvcPct > 0 ? `${c.calculatedRvcPct}%` : '—'}
                  </td>
                  <td className="right tnum">{c.dutySavedAmount > 0 ? fmtUsd(c.dutySavedAmount) : '—'}</td>
                  <td><Badge text={c.statusText} css={c.statusCss} /></td>
                  <td className="right" onClick={e => e.stopPropagation()}>
                    <div className="row" style={{ justifyContent: 'flex-end', gap: 5 }}>
                      <button type="button" className="btn ghost xs" title="PDF C/O" onClick={() => api.exportCoCertificatePdf(c.id).catch(err => setMsg({ ok: false, text: err.message }))}>PDF</button>
                      {c.status !== 4 && (
                        <button type="button" className="btn gray xs" title="Xóa" onClick={e => removeCo(e, c.id, c.coNumber)}><Icon name="trash" size={12} /></button>
                      )}
                    </div>
                  </td>
                </tr>
              ))}
              {rows.length === 0 && <tr><td colSpan={10} className="muted" style={{ padding: 22 }}>Chưa có hồ sơ C/O phù hợp.</td></tr>}
            </tbody>
          </table>
        </div>
        <Pager page={data.page} pageSize={pageSize} totalCount={data.totalCount} totalPages={data.totalPages}
          onPage={setPage} onPageSize={(ps) => { setPageSize(ps); setPage(1) }} />
      </div>

      {selectedId && <CoDetailDrawer id={selectedId} onClose={() => setSelectedId(null)} onChanged={() => load(page, pageSize)} />}
      {showCreate && <CoCreateModal onClose={() => setShowCreate(false)} onCreated={(id) => { setShowCreate(false); setSelectedId(id); load(1, pageSize) }} />}
    </>
  )
}

function CoDetailDrawer({ id, onClose, onChanged }) {
  const [c, setC] = useState(null)
  const [hsInput, setHsInput] = useState('')
  const [rvc, setRvc] = useState({ fob: 0, vnm: 0, vom: 0, criterion: 'RVC' })
  const [actor, setActor] = useState('')
  const [rejectReason, setRejectReason] = useState('')
  const [dossier, setDossier] = useState({ commercialInvoice: true, packingList: true, billOfLading: false, bomRvcTable: false, supplierDeclaration: false, processFlowchart: false })
  const [xmlModal, setXmlModal] = useState('')
  const [msg, setMsg] = useState(null)

  const load = async () => {
    const r = await api.co(id)
    setC(r.data)
    setHsInput(r.data.hsCode || '')
    setRvc({ fob: r.data.fobTotalValue || 0, vnm: r.data.vnmTotalValue || 0, vom: r.data.vomTotalValue || 0, criterion: r.data.criterionUsed || 'RVC' })
    try {
      const dj = JSON.parse(r.data.dossierChecklistJson || '{}')
      setDossier({
        commercialInvoice: !!dj.commercialInvoice,
        packingList: !!dj.packingList,
        billOfLading: !!dj.billOfLading,
        bomRvcTable: !!dj.bomRvcTable,
        supplierDeclaration: !!dj.supplierDeclaration,
        processFlowchart: !!dj.processFlowchart
      })
    } catch { /* ignore */ }
  }
  useEffect(() => { load() }, [id])

  const run = async (fn) => {
    try {
      const r = await fn()
      setMsg({ ok: true, text: r.data.msg })
      await load()
      onChanged()
    } catch (e) {
      setMsg({ ok: false, text: e.message })
      await load()
    }
  }

  if (!c) return <Drawer title="Đang tải hồ sơ C/O…" onClose={onClose}><p className="muted">Đang tải…</p></Drawer>

  const steps = ['Draft', 'HS Verified', 'RVC >=40%', 'Approved', 'Issued']
  const curIdx = c.status <= 4 ? c.status : 1
  const previewRvc = Number(rvc.fob) > 0 ? (((Number(rvc.fob) - Number(rvc.vnm)) / Number(rvc.fob)) * 100).toFixed(2) : '0.00'

  return (
    <Drawer
      title={`C/O ${c.coNumber}`}
      subtitle={`${c.formType} (${c.ftaCode}) · Lô ${c.lotCode}`}
      badge={<Badge text={c.statusText} css={c.statusCss} />}
      onClose={onClose}
      footer={
        <>
          <div className="row" style={{ gap: 6 }}>
            {c.status < 5 && (
              <>
                <input style={{ width: 170, padding: '4px 8px', fontSize: 12 }} placeholder="Lý do từ chối/thu hồi..." value={rejectReason} onChange={e => setRejectReason(e.target.value)} />
                <button type="button" className="btn danger sm" onClick={() => run(() => api.rejectCo(c.id, { reason: rejectReason }))}>
                  {c.status === 4 ? 'Thu hồi C/O' : 'Từ chối'}
                </button>
              </>
            )}
          </div>
          <div className="row" style={{ gap: 6 }}>
            <button type="button" className="btn ghost sm" onClick={() => api.getCoEcosysXml(c.id).then(setXmlModal).catch(e => setMsg({ ok: false, text: e.message }))}>
              <Icon name="file" size={14} /> XML ECOSYS
            </button>
            <button type="button" className="btn ghost sm" onClick={() => api.exportCoDossierPdf(c.id).catch(e => setMsg({ ok: false, text: e.message }))}>
              <Icon name="printer" size={14} /> Hồ sơ PDF
            </button>
            <button type="button" className="btn sm" onClick={() => api.exportCoCertificatePdf(c.id).catch(e => setMsg({ ok: false, text: e.message }))}>
              <Icon name="printer" size={14} /> C/O PDF
            </button>
          </div>
        </>
      }
    >
      <Flash msg={msg} />
      {c.rejectionReason && <div className="flash err">Lý do từ chối/thu hồi: {c.rejectionReason}</div>}

      <div className="stepper">
        {steps.map((lbl, idx) => (
          <div key={lbl} className={`step-node ${c.status > idx && c.status <= 4 ? 'done' : curIdx === idx ? 'active' : ''}`}>
            <div className="step-dot">{c.status > idx && c.status <= 4 ? '✓' : idx + 1}</div>
            <span className="step-label">{lbl}</span>
            {idx < steps.length - 1 && <div className="step-line" />}
          </div>
        ))}
      </div>

      <div className="dl">
        <div className="dl-item"><span className="k">Sản phẩm</span><span className="v">{c.productName}</span></div>
        <div className="dl-item"><span className="k">HS Code / PSR</span><span className="v mono">{c.hsCode} ({c.criterionUsed})</span></div>
        <div className="dl-item"><span className="k">Thuế MFN &rarr; FTA</span><span className="v tnum">{c.mfnDutyRatePct}% &rarr; {c.ftaDutyRatePct}%</span></div>
        <div className="dl-item"><span className="k">Tiết kiệm thuế ước tính</span><span className="v tnum" style={{ color: 'var(--ok)' }}>{fmtUsd(c.dutySavedAmount)}</span></div>
      </div>

      {/* Step 1: HS Code Verify */}
      <div className="card" style={{ background: 'var(--surface-subtle)' }}>
        <div className="section-h" style={{ marginTop: 0 }}>Bước 1: Xác minh HS Code & Biểu thuế FTA</div>
        <div className="row" style={{ alignItems: 'flex-end' }}>
          <Field label="Mã HS Code (tối thiểu 6 chữ số)">
            <input value={hsInput} onChange={e => setHsInput(e.target.value)} placeholder="VD: 9405.21.90" />
          </Field>
          <Field label="Chuyên viên xác minh">
            <input value={actor} onChange={e => setActor(e.target.value)} placeholder="Chuyên viên XNK" />
          </Field>
          <button type="button" className="btn sm" disabled={c.status >= 3} onClick={() => run(() => api.verifyCoHs(c.id, { hsCode: hsInput, actor }))}>
            Xác minh HS Code
          </button>
        </div>
        {c.verifiedBy && <div className="muted" style={{ marginTop: 6 }}>Đã xác minh bởi: <strong>{c.verifiedBy}</strong> ({fmtDateTime(c.verifiedAt)})</div>}
      </div>

      {/* Step 2: Calculate RVC */}
      <div className="card" style={{ background: 'var(--surface-subtle)' }}>
        <div className="section-h" style={{ marginTop: 0 }}>Bước 2: Tính Hàm lượng Giá trị Khu vực — RVC = ((FOB - VNM) / FOB) &times; 100%</div>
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
          <Field label="Tiêu chí">
            <select value={rvc.criterion} onChange={e => setRvc({ ...rvc, criterion: e.target.value })}>
              <option value="RVC">RVC (&ge;{c.rvcThresholdPct}%)</option>
              <option value="WO">WO (Xuất xứ thuần túy)</option>
              <option value="CTC">CTC / CTH (Chuyển đổi mã HS)</option>
            </select>
          </Field>
        </div>
        <div className="row" style={{ justifyContent: 'space-between', marginTop: 10 }}>
          <div className="tnum">
            Dự tính Build-Down: <strong style={{ color: Number(previewRvc) >= c.rvcThresholdPct ? 'var(--ok)' : 'var(--err)' }}>{previewRvc}%</strong>
            <span className="muted"> (Ngưỡng {c.formType}: &ge;{c.rvcThresholdPct}%)</span>
          </div>
          <button type="button" className="btn sm" disabled={c.status === 0 || c.status >= 4}
            onClick={() => run(() => api.calcCoRvc(c.id, { fobTotalValue: Number(rvc.fob), vnmTotalValue: Number(rvc.vnm), vomTotalValue: Number(rvc.vom), criterion: rvc.criterion }))}>
            Tính & Lưu RVC
          </button>
        </div>
      </div>

      {/* Step 3 & 4: Approve -> Issue */}
      <div className="card" style={{ background: 'var(--brand-soft)', borderColor: 'var(--brand-border)' }}>
        <div className="section-h" style={{ marginTop: 0 }}>Bước 3 & 4: Phê duyệt Compliance & Cấp số C/O chính thức</div>
        <div className="row" style={{ justifyContent: 'space-between' }}>
          <div className="muted">
            {c.approvedBy ? `Đã duyệt bởi ${c.approvedBy} lúc ${fmtDateTime(c.approvedAt)}` : 'Yêu cầu RvcCalculated (>=40%) để mở khóa phê duyệt.'}
            {c.issuedAt ? ` · Đã cấp số ${c.coNumber} (${fmtDateTime(c.issuedAt)})` : ''}
          </div>
          <div className="row" style={{ gap: 8 }}>
            <button type="button" className="btn warning sm" disabled={c.status !== 2} onClick={() => run(() => api.approveCo(c.id, { actor: actor || 'Trưởng phòng XNK' }))}>
              Phê duyệt C/O
            </button>
            <button type="button" className="btn success sm" disabled={c.status !== 3} onClick={() => run(() => api.issueCo(c.id, { actor }))}>
              Cấp C/O chính thức
            </button>
          </div>
        </div>
      </div>

      {/* Bộ chứng từ Dossier & SHA-256 Verification Hash */}
      <div className="card" style={{ marginBottom: 0 }}>
        <div className="section-h" style={{ marginTop: 0 }}>
          <span>Bộ chứng từ Kiểm định Xuất xứ (Dossier · Lưu trữ 5 năm)</span>
          {c.verificationHash && <span className="pill mono">Hash: {c.verificationHash}</span>}
        </div>
        <div className="form-grid" style={{ marginBottom: 10 }}>
          {[
            ['commercialInvoice', 'Hóa đơn thương mại (Invoice)'],
            ['packingList', 'Phiếu đóng gói (Packing List)'],
            ['billOfLading', 'Vận đơn (B/L / AWB)'],
            ['bomRvcTable', 'Bảng kê BOM & Tính RVC'],
            ['supplierDeclaration', 'Cam kết xuất xứ NCC (LTSD)'],
            ['processFlowchart', 'Sơ đồ quy trình sản xuất']
          ].map(([k, lbl]) => (
            <label key={k} style={{ display: 'flex', alignItems: 'center', gap: 7, margin: 0 }}>
              <input type="checkbox" checked={!!dossier[k]} onChange={e => setDossier({ ...dossier, [k]: e.target.checked })} />
              <span>{lbl}</span>
            </label>
          ))}
        </div>
        <button type="button" className="btn ghost sm" onClick={() => run(() => api.updateCoDossier(c.id, dossier))}>
          Lưu Bộ chứng từ & Cập nhật Verification Hash
        </button>
      </div>

      {xmlModal && (
        <Modal wide title={`XML ECOSYS — ${c.coNumber}`} onClose={() => setXmlModal('')} footer={
          <>
            <button type="button" className="btn ghost sm" onClick={() => navigator.clipboard?.writeText(xmlModal)}>Copy XML</button>
            <button type="button" className="btn sm" onClick={() => {
              const blob = new Blob([xmlModal], { type: 'application/xml;charset=utf-8' })
              const u = URL.createObjectURL(blob); const a = document.createElement('a'); a.href = u; a.download = `${c.coNumber}-ecosys.xml`; a.click(); URL.revokeObjectURL(u)
            }}>Tải tệp .xml</button>
          </>
        }>
          <pre className="mono" style={{ fontSize: 11.5, background: '#0f172a', color: '#e2e8f0', padding: 14, borderRadius: 8, overflowX: 'auto', maxHeight: 420 }}>{xmlModal}</pre>
        </Modal>
      )}
    </Drawer>
  )
}

function CoCreateModal({ onClose, onCreated }) {
  const [lots, setLots] = useState([])
  const [f, setF] = useState({ formType: 'Form E', ftaCode: 'ACFTA', lotId: '', lotCode: '', productName: '', hsCode: '', destinationCountry: 'CN', fobTotalValue: 10000, vnmTotalValue: 4000, vomTotalValue: 6000 })
  const [err, setErr] = useState('')

  useEffect(() => { api.lots().then(r => setLots(r.data)) }, [])

  const pickLot = (lotId) => {
    const lot = lots.find(x => x.id === Number(lotId))
    if (!lot) { setF({ ...f, lotId: '' }); return }
    const fob = lot.fobUnitValue > 0 ? Number((lot.fobUnitValue * lot.quantity).toFixed(2)) : f.fobTotalValue
    setF({ ...f, lotId: lot.id, lotCode: lot.code, productName: lot.productName, hsCode: lot.hsCode || '', fobTotalValue: fob })
  }

  const save = async () => {
    try {
      if (!f.lotCode.trim() && !f.productName.trim()) { setErr('Cần chọn lô hoặc nhập tên sản phẩm.'); return }
      const r = await api.createCo({
        ...f,
        lotId: f.lotId ? Number(f.lotId) : null,
        fobTotalValue: Number(f.fobTotalValue),
        vnmTotalValue: Number(f.vnmTotalValue),
        vomTotalValue: Number(f.vomTotalValue)
      })
      onCreated(r.data.id)
    } catch (e) { setErr(e.message) }
  }

  return (
    <Modal title="Lập hồ sơ C/O Form E / Form D mới" onClose={onClose} footer={
      <><button type="button" className="btn gray sm" onClick={onClose}>Hủy</button><button type="button" className="btn sm" onClick={save}>Khởi tạo hồ sơ C/O</button></>
    }>
      {err && <Flash msg={{ ok: false, text: err }} />}
      <div className="form-grid">
        <Field label="Chọn Lô sản xuất (tự điền)">
          <select value={f.lotId} onChange={e => pickLot(e.target.value)}>
            <option value="">— Nhập thủ công / chọn lô —</option>
            {lots.map(l => <option key={l.id} value={l.id}>{l.code} — {l.productName}</option>)}
          </select>
        </Field>
        <Field label="Form C/O">
          <select value={f.formType} onChange={e => {
            const ft = e.target.value
            const fta = ft === 'Form D' ? 'ATIGA' : ft === 'Form RCEP' ? 'RCEP' : ft.includes('EUR') ? 'EVFTA' : 'ACFTA'
            setF({ ...f, formType: ft, ftaCode: fta })
          }}>
            <option value="Form E">Form E (ACFTA)</option>
            <option value="Form D">Form D (ATIGA)</option>
            <option value="Form RCEP">Form RCEP</option>
            <option value="EUR.1 / REX">EUR.1 (EVFTA)</option>
          </select>
        </Field>
        <Field label="Tên sản phẩm *">
          <input value={f.productName} onChange={e => setF({ ...f, productName: e.target.value })} />
        </Field>
        <Field label="Mã lô">
          <input value={f.lotCode} onChange={e => setF({ ...f, lotCode: e.target.value })} />
        </Field>
        <Field label="Mã HS Code">
          <input placeholder="VD: 9405.21.90" value={f.hsCode} onChange={e => setF({ ...f, hsCode: e.target.value })} />
        </Field>
        <Field label="Thị trường nhập khẩu">
          <input placeholder="VD: CN, SG, JP, EU" value={f.destinationCountry} onChange={e => setF({ ...f, destinationCountry: e.target.value })} />
        </Field>
        <Field label="Tổng FOB (USD)">
          <input type="number" value={f.fobTotalValue} onChange={e => setF({ ...f, fobTotalValue: e.target.value })} />
        </Field>
        <Field label="VNM dự kiến (USD)">
          <input type="number" value={f.vnmTotalValue} onChange={e => setF({ ...f, vnmTotalValue: e.target.value })} />
        </Field>
      </div>
    </Modal>
  )
}

/* ── EPCIS CTE Event Timeline ─────────────────────────────────────────────── */
export function EpcisTimeline() {
  const [data, setData] = useState({ items: [], totalCount: 0, page: 1, pageSize: 15, totalPages: 1 })
  const [bizStep, setBizStep] = useState('')
  const [q, setQ] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [showAdd, setShowAdd] = useState(false)
  const [msg, setMsg] = useState(null)

  const load = async (p = page, ps = pageSize) => {
    const r = await api.epcisTimeline({ bizStep, q, page: p, pageSize: ps })
    setData(r.data)
  }
  useEffect(() => { load(page, pageSize) }, [page, pageSize, bizStep])

  const rows = data.items || []
  const pipelineSteps = ['Commissioning', 'Packing', 'Shipping', 'Customs', 'Receiving']

  return (
    <>
      <Flash msg={msg} />
      <div className="stage-grid">
        {pipelineSteps.map((st, idx) => (
          <button key={st} type="button"
            className={`stage-pill-card ${bizStep === st ? 'active' : ''}`}
            onClick={() => { setBizStep(bizStep === st ? '' : st); setPage(1) }}>
            <div className="muted" style={{ fontSize: 11 }}>Bước {idx + 1} · EPCIS BizStep</div>
            <div style={{ fontSize: 15, fontWeight: 700, marginTop: 2 }}>{st}</div>
          </button>
        ))}
      </div>

      <div className="card">
        <div className="card-header">
          <div>
            <h1 className="card-title">Nhật ký Chuỗi Sự kiện EPCIS 2.0 (Hash Chain)</h1>
            <div className="muted">Theo dõi toàn bộ điểm kiểm soát CTE từ Commissioning &rarr; Packing &rarr; Shipping &rarr; Customs &rarr; Receiving</div>
          </div>
          <div className="row">
            <button type="button" className="btn ghost sm" onClick={() => api.exportTableExcel({
              title: 'Nhat ky Su kien EPCIS CTE',
              fileName: 'MiniOrigin-EPCIS.xlsx',
              headers: ['Mã lô', 'Sản phẩm', 'BizStep', 'Sự kiện CTE', 'Địa điểm GLN', 'Thời gian', 'Người thực hiện', 'SHA256 Hash'],
              rows: rows.map(e => [e.lotCode, e.productName, e.bizStep, e.cteName, e.gln, fmtDateTime(e.eventTime), e.operator || '', e.eventHash || ''])
            }).catch(e => setMsg({ ok: false, text: e.message }))}><Icon name="file" size={14} /> Xuất Excel (.xlsx)</button>
            <button type="button" className="btn sm" onClick={() => setShowAdd(true)}><Icon name="plus" size={14} /> Ghi sự kiện EPCIS</button>
          </div>
        </div>

        <div className="filter-bar">
          <div className="f-item" style={{ maxWidth: 320 }}>
            <label>Tìm theo mã lô, sự kiện, người thực hiện, hash</label>
            <input placeholder="VD: HUB-USBC, VNACCS, QC..." value={q} onChange={e => setQ(e.target.value)} onKeyDown={e => e.key === 'Enter' && (setPage(1), load(1, pageSize))} />
          </div>
          <div className="f-item" style={{ maxWidth: 180 }}>
            <label>BizStep</label>
            <select value={bizStep} onChange={e => { setBizStep(e.target.value); setPage(1) }}>
              <option value="">— Tất cả —</option>
              {BIZ_STEPS.map(b => <option key={b} value={b}>{b}</option>)}
            </select>
          </div>
          <button type="button" className="btn ghost sm" onClick={() => { setPage(1); load(1, pageSize) }}><Icon name="search" size={14} /> Lọc</button>
        </div>

        <div className="table-wrap">
          <table>
            <thead>
              <tr><th>Lô sản xuất</th><th>BizStep</th><th>Sự kiện CTE</th><th>Địa điểm GLN</th><th>Thời gian</th><th>Người TH / KDE</th><th>SHA-256 Hash</th></tr>
            </thead>
            <tbody>
              {rows.map(e => (
                <tr key={e.id}>
                  <td>
                    <div className="mono" style={{ fontWeight: 700 }}>{e.lotCode}</div>
                    <div className="muted cell-ellipsis" style={{ maxWidth: 165 }}>{e.productName}</div>
                  </td>
                  <td><Badge text={e.bizStep} css="info" /></td>
                  <td><strong>{e.cteName}</strong></td>
                  <td className="muted cell-ellipsis" style={{ maxWidth: 175 }}>{e.gln}</td>
                  <td className="tnum muted">{fmtDateTime(e.eventTime)}</td>
                  <td>
                    <div>{e.operator || '—'}</div>
                    <div className="row" style={{ gap: 4, marginTop: 2 }}>
                      {parseKde(e.kde).slice(0, 2).map(([k, v]) => <span key={k} className="pill">{k}: {v}</span>)}
                    </div>
                  </td>
                  <td className="mono muted" style={{ fontSize: 11 }}>{e.eventHash ? `${e.eventHash.slice(0, 12)}…` : '—'}</td>
                </tr>
              ))}
              {rows.length === 0 && <tr><td colSpan={7} className="muted" style={{ padding: 20 }}>Chưa có sự kiện phù hợp.</td></tr>}
            </tbody>
          </table>
        </div>
        <Pager page={data.page} pageSize={pageSize} totalCount={data.totalCount} totalPages={data.totalPages}
          onPage={setPage} onPageSize={(ps) => { setPageSize(ps); setPage(1) }} />
      </div>

      {showAdd && <QuickEpcisModal onClose={() => setShowAdd(false)} onSaved={() => { setShowAdd(false); setMsg({ ok: true, text: 'Đã ghi sự kiện EPCIS & nối chuỗi SHA-256.' }); load(1, pageSize) }} />}
    </>
  )
}

function QuickEpcisModal({ onClose, onSaved }) {
  const [lots, setLots] = useState([])
  const [ctes, setCtes] = useState([])
  const [glns, setGlns] = useState([])
  const [f, setF] = useState({ lotId: '', cteId: '', glnId: '', bizStep: 'Commissioning', operator: '', note: '' })
  const [err, setErr] = useState('')
  useEffect(() => {
    Promise.all([api.lots(), api.ctes(), api.glns()]).then(([rl, rc, rg]) => {
      setLots(rl.data); setCtes(rc.data); setGlns(rg.data)
    })
  }, [])
  const save = async () => {
    try {
      if (!f.lotId || !f.cteId) { setErr('Cần chọn Lô và Loại sự kiện CTE.'); return }
      await api.addEvent(Number(f.lotId), { cteId: Number(f.cteId), glnId: f.glnId ? Number(f.glnId) : null, bizStep: f.bizStep, operator: f.operator, note: f.note, kde: {} })
      onSaved()
    } catch (e) { setErr(e.message) }
  }
  return (
    <Modal title="Ghi nhanh sự kiện EPCIS CTE" onClose={onClose} footer={
      <><button type="button" className="btn gray sm" onClick={onClose}>Hủy</button><button type="button" className="btn sm" onClick={save}>Ghi sự kiện</button></>
    }>
      {err && <Flash msg={{ ok: false, text: err }} />}
      <div className="form-grid">
        <Field label="Lô sản xuất *">
          <select value={f.lotId} onChange={e => setF({ ...f, lotId: e.target.value })}>
            <option value="">— Chọn lô —</option>
            {lots.map(l => <option key={l.id} value={l.id}>{l.code} — {l.productName}</option>)}
          </select>
        </Field>
        <Field label="Loại sự kiện (CTE) *">
          <select value={f.cteId} onChange={e => setF({ ...f, cteId: e.target.value })}>
            <option value="">— Chọn CTE —</option>
            {ctes.map(c => <option key={c.id} value={c.id}>{c.name}</option>)}
          </select>
        </Field>
        <Field label="Giai đoạn BizStep">
          <select value={f.bizStep} onChange={e => setF({ ...f, bizStep: e.target.value })}>
            {BIZ_STEPS.map(b => <option key={b} value={b}>{b}</option>)}
          </select>
        </Field>
        <Field label="Địa điểm GLN">
          <select value={f.glnId} onChange={e => setF({ ...f, glnId: e.target.value })}>
            <option value="">— Chọn GLN —</option>
            {glns.map(g => <option key={g.id} value={g.id}>{g.name}</option>)}
          </select>
        </Field>
        <Field label="Người thực hiện">
          <input value={f.operator} onChange={e => setF({ ...f, operator: e.target.value })} placeholder="VD: Hải quan Hữu Nghị" />
        </Field>
        <Field label="Ghi chú">
          <input value={f.note} onChange={e => setF({ ...f, note: e.target.value })} />
        </Field>
      </div>
    </Modal>
  )
}

/* ── Origin Compliance BI Report ──────────────────────────────────────────── */
export function OriginBi() {
  const [bi, setBi] = useState(null)
  const [vnmShockPct, setVnmShockPct] = useState(0)
  const [err, setErr] = useState('')
  useEffect(() => { api.originBi().then(r => setBi(r.data)).catch(e => setErr(e.message)) }, [])

  if (err) return <Flash msg={{ ok: false, text: err }} />
  if (!bi) return <div className="card muted">Đang tổng hợp báo cáo tuân thủ xuất xứ BI…</div>

  const s = bi.summary
  const funnelMax = Math.max(1, ...(bi.coFunnel || []).map(x => x.count))

  return (
    <>
      <div className="kpi-grid">
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Tổng kim ngạch FOB theo dõi</span><div className="kpi-icon"><Icon name="bar" size={17} /></div></div>
          <div className="kpi-val">{fmtUsd(s.totalFobValue)}</div>
          <div className="kpi-sub"><span>{s.totalCo} hồ sơ C/O ({s.issuedCo} đã cấp)</span></div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Thuế NK đã tiết kiệm (FTA)</span><div className="kpi-icon"><Icon name="cert" size={17} /></div></div>
          <div className="kpi-val" style={{ color: 'var(--ok)' }}>{fmtUsd(s.totalDutySaved)}</div>
          <div className="kpi-sub"><span>Tiềm năng pipeline: {fmtUsd(s.potentialDutySaved)}</span></div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">RVC bình quân toàn chuỗi</span><div className="kpi-icon"><Icon name="activity" size={17} /></div></div>
          <div className="kpi-val">{s.avgRvcPct}%</div>
          <div className="kpi-sub"><span>Cảnh báo cận ngưỡng: {s.atRiskCount} hồ sơ</span></div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Độ phủ EPCIS End-to-End</span><div className="kpi-icon"><Icon name="box" size={17} /></div></div>
          <div className="kpi-val">{s.e2eCompletenessPct}%</div>
          <div className="kpi-sub"><span>{s.totalLots} lô · Thu hồi: {s.recalledLots}</span></div>
        </div>
        {bi.customsSummary && (
          <div className="kpi">
            <div className="kpi-top"><span className="kpi-label">Hải quan & Nợ C/O 30d</span><div className="kpi-icon"><Icon name="shield" size={17} /></div></div>
            <div className="kpi-val" style={{ color: bi.customsSummary.overdueCoDebtCount > 0 ? 'var(--err)' : 'var(--ok)' }}>
              {bi.customsSummary.greenCount}/{bi.customsSummary.totalDeclarations} Xanh
            </div>
            <div className="kpi-sub"><span>Nợ C/O: {bi.customsSummary.pendingCoDebtCount + bi.customsSummary.overdueCoDebtCount} · Hồ sơ 5 năm: {bi.customsSummary.archive5YrReadyCount}</span></div>
          </div>
        )}
      </div>

      <div className="charts-grid">
        <div className="card">
          <div className="card-header">
            <h2 className="card-title">Phễu chuyển đổi hồ sơ C/O (Funnel)</h2>
            <div className="row">
              <button type="button" className="btn ghost xs" onClick={() => api.exportBiExcel().catch(e => alert(e.message))}><Icon name="file" size={13} /> Excel BI</button>
              <button type="button" className="btn ghost xs" onClick={() => api.exportBiPdf().catch(e => alert(e.message))}><Icon name="printer" size={13} /> PDF BI</button>
            </div>
          </div>
          <svg viewBox="0 0 460 190" style={{ width: '100%', height: 190 }}>
            {(bi.coFunnel || []).slice(0, 6).map((x, i) => {
              const y = 10 + i * 30
              const w = Math.max(8, (x.count / funnelMax) * 210)
              return (
                <g key={x.status}>
                  <text x="4" y={y + 15} fontSize="11.5" fill="#334155" fontWeight="600">{x.label}</text>
                  <rect x="140" y={y + 2} width="210" height="16" rx="5" fill="#f1f5f9" />
                  <rect x="140" y={y + 2} width={w} height="16" rx="5" fill={x.status === 4 ? '#059669' : x.status >= 5 ? '#dc2626' : '#065f46'} />
                  <text x="362" y={y + 15} fontSize="11.5" fill="#0f172a" fontWeight="700" className="tnum">{x.count} ({fmtUsd(x.fobValue)})</text>
                </g>
              )
            })}
          </svg>
        </div>

        <div className="card">
          <div className="card-header"><h2 className="card-title">Hiệu quả theo Hiệp định / Form C/O</h2></div>
          <div className="table-wrap">
            <table>
              <thead><tr><th>Form C/O</th><th className="right">Tổng</th><th className="right">Đã cấp</th><th className="right">RVC TB</th><th className="right">Tiết kiệm ($)</th></tr></thead>
              <tbody>
                {(bi.byForm || []).map(f => (
                  <tr key={f.formType}>
                    <td><strong>{f.formType}</strong></td>
                    <td className="right tnum">{f.total}</td>
                    <td className="right tnum">{f.issued}</td>
                    <td className="right tnum">{f.avgRvcPct}%</td>
                    <td className="right tnum" style={{ color: 'var(--ok)', fontWeight: 700 }}>{fmtUsd(f.dutySaved)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      </div>

      <div className="card">
        <div className="card-header">
          <div>
            <h2 className="card-title">Ma trận Độ nhạy RVC & Cảnh báo rủi ro mất ưu đãi FTA</h2>
            <div className="muted">Biên an toàn = RVC thực tế - Ngưỡng PSR (40%) · Kéo thanh trượt Stress Test biến động giá NVL nhập khẩu VNM</div>
          </div>
          <div className="row" style={{ gap: 10 }}>
            <label style={{ fontSize: 12, fontWeight: 700, display: 'flex', alignItems: 'center', gap: 8 }}>
              <span>Shock giá VNM: <strong style={{ color: vnmShockPct > 0 ? 'var(--err)' : 'var(--brand)' }}>{vnmShockPct >= 0 ? `+${vnmShockPct}%` : `${vnmShockPct}%`}</strong></span>
              <input type="range" min="-15" max="25" step="1" value={vnmShockPct} onChange={e => setVnmShockPct(Number(e.target.value))} style={{ width: 140 }} />
            </label>
            {vnmShockPct !== 0 && (
              <button type="button" className="btn ghost xs" onClick={() => setVnmShockPct(0)}>Đặt lại 0%</button>
            )}
          </div>
        </div>
        <div className="table-wrap">
          <table>
            <thead><tr><th>Số C/O</th><th>Form</th><th>Mã lô · Sản phẩm</th><th>HS Code</th><th className="right">FOB ($)</th><th className="right">VNM ($)</th><th className="right">RVC {vnmShockPct !== 0 ? 'Dự phóng' : '%'}</th><th className="right">Biên (+/-)</th><th>Đánh giá rủi ro</th><th>Trạng thái</th></tr></thead>
            <tbody>
              {(bi.rvcSensitivity || []).map(r => {
                const fob = Number(r.fobTotalValue || 0)
                const vnmAdj = Number(r.vnmTotalValue || 0) * (1 + vnmShockPct / 100)
                const projRvc = vnmShockPct === 0 || fob <= 0 ? Number(r.calculatedRvcPct || 0) : Number((((fob - vnmAdj) / fob) * 100).toFixed(1))
                const projMargin = vnmShockPct === 0 ? Number(r.marginBuffer || 0) : Number((projRvc - 40).toFixed(1))
                const projRisk = projMargin < 0 ? 'Không đạt (<40%)' : projMargin < 3 ? 'Rủi ro cao (cận ngưỡng)' : 'An toàn'
                return (
                <tr key={r.id}>
                  <td className="mono" style={{ fontWeight: 600 }}>{r.coNumber}</td>
                  <td>{r.formType}</td>
                  <td><span className="mono">{r.lotCode}</span> · {r.productName}</td>
                  <td className="mono">{r.hsCode}</td>
                  <td className="right tnum">{fmtUsd(r.fobTotalValue)}</td>
                  <td className="right tnum">{fmtUsd(vnmAdj)}</td>
                  <td className="right tnum" style={{ fontWeight: 700 }}>{projRvc}%</td>
                  <td className="right tnum" style={{ color: projMargin < 0 ? 'var(--err)' : projMargin < 3 ? 'var(--warn)' : 'var(--ok)', fontWeight: 700 }}>
                    {projMargin >= 0 ? `+${projMargin}%` : `${projMargin}%`}
                  </td>
                  <td><Badge text={projRisk} css={projRisk.includes('Không') ? 'danger' : projRisk.includes('Rủi ro') ? 'warning' : 'success'} /></td>
                  <td><Badge text={r.statusText} css={r.statusCss} /></td>
                </tr>
                )
              })}
            </tbody>
          </table>
        </div>
      </div>

      {(bi.dutySavingsByFta?.length > 0 || bi.coDebtAlerts?.length > 0) && (
        <div className="charts-grid">
          <div className="card">
            <div className="card-header"><h2 className="card-title">Tiết kiệm Thuế Quan theo Hiệp định FTA</h2></div>
            <div className="table-wrap">
              <table>
                <thead><tr><th>Hiệp định</th><th className="right">Số C/O</th><th className="right">Đã cấp</th><th className="right">FOB ($)</th><th className="right">Tiết kiệm ($)</th></tr></thead>
                <tbody>
                  {(bi.dutySavingsByFta || []).map(x => (
                    <tr key={x.ftaCode}>
                      <td><Badge text={x.ftaCode} css="primary" /></td>
                      <td className="right tnum">{x.coCount}</td>
                      <td className="right tnum">{x.issuedCount}</td>
                      <td className="right tnum">{fmtUsd(x.fobValue)}</td>
                      <td className="right tnum" style={{ color: 'var(--ok)', fontWeight: 700 }}>{fmtUsd(x.dutySaved)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </div>

          <div className="card">
            <div className="card-header"><h2 className="card-title">Cảnh báo Tờ khai Nợ C/O / Rủi ro Truy thu MFN</h2></div>
            <div className="table-wrap">
              <table>
                <thead><tr><th>Số tờ khai</th><th>Luồng</th><th>HS Code</th><th className="right">Thuế treo ($)</th><th>Hạn C/O</th></tr></thead>
                <tbody>
                  {(bi.coDebtAlerts || []).map(a => (
                    <tr key={a.id}>
                      <td className="mono" style={{ fontWeight: 700 }}>{a.declNo}</td>
                      <td><Badge text={a.channelColor} css={a.channelColor === 'Red' ? 'danger' : 'warning'} /></td>
                      <td className="mono">{a.hsCode}</td>
                      <td className="right tnum" style={{ color: 'var(--err)', fontWeight: 700 }}>{fmtUsd(a.dutySavedUsd)}</td>
                      <td><Badge text={a.coDebtStatus === 'Overdue' ? `Quá hạn (${Math.abs(a.daysRemaining)}d)` : `Còn ${Math.max(0, a.daysRemaining)}d`} css={a.coDebtStatus === 'Overdue' ? 'danger' : 'warning'} /></td>
                    </tr>
                  ))}
                  {(bi.coDebtAlerts || []).length === 0 && <tr><td colSpan={5} className="muted" style={{ padding: 16 }}>Không có tờ khai nợ C/O tồn đọng.</td></tr>}
                </tbody>
              </table>
            </div>
          </div>
        </div>
      )}
    </>
  )
}
