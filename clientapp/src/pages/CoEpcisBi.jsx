import React, { useEffect, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { api, fmtDate, fmtDateTime, fmtUsd, CO_STATUSES, BIZ_STEPS, parseKde } from '../api'
import { Icon, Badge, Flash, Field, Modal, Pager } from '../components/Ui'
import { useVinaPageExport } from '../vinacore-ui/index.js'

/* ── C/O Form E / Form D Certificate Workflow ────────────────────────────── */
export function CoCertificates() {
  const navigate = useNavigate()
  const [data, setData] = useState({ items: [], totalCount: 0, page: 1, pageSize: 15, totalPages: 1 })
  const [allCos, setAllCos] = useState([])
  const [q, setQ] = useState('')
  const [status, setStatus] = useState('')
  const [formType, setFormType] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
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

  useVinaPageExport({
    title: 'Hồ sơ Chứng nhận Xuất xứ C/O (Form E / Form D / RCEP)',
    onExportExcel: () => api.exportTableExcel({
      title: 'Danh sách Hồ sơ C/O Form E / Form D',
      fileName: 'MiniOrigin-CO.xlsx',
      headers: ['Số C/O', 'Form', 'FTA', 'Lô', 'Sản phẩm', 'HS Code', 'FOB ($)', 'VNM ($)', 'RVC %', 'Tiết kiệm thuế ($)', 'Trạng thái'],
      rows: rows.map(c => [c.coNumber, c.formType, c.ftaCode, c.lotCode, c.productName, c.hsCode, c.fobTotalValue, c.vnmTotalValue, c.calculatedRvcPct, c.dutySavedAmount, c.statusText])
    }),
    onExportPdf: () => api.exportTablePdf({
      title: 'DANH SÁCH CHỨNG NHẬN XUẤT XỨ C/O',
      fileName: 'MiniOrigin-CO.pdf',
      headers: ['Số C/O', 'Form', 'Mã lô', 'HS Code', 'FOB ($)', 'RVC %', 'Tiết kiệm ($)', 'Trạng thái'],
      rows: rows.map(c => [c.coNumber, c.formType, c.lotCode, c.hsCode, fmtUsd(c.fobTotalValue), `${c.calculatedRvcPct}%`, fmtUsd(c.dutySavedAmount), c.statusText])
    })
  }, [rows])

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
            <button type="button" className="btn sm" onClick={() => navigate('/co/new')}><Icon name="plus" size={14} /> Lập hồ sơ C/O</button>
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

        <div className="table-wrap" data-no-row-detail="true">
          <table data-no-row-detail="true">
            <thead>
              <tr>
                <th>Số C/O</th><th>Form / FTA</th><th>Mã lô · Sản phẩm</th><th>HS Code</th><th>Nước nhập</th>
                <th className="right">FOB</th><th className="right">RVC (%)</th><th className="right">Tiết kiệm thuế</th><th>Trạng thái</th><th className="right">Thao tác</th>
              </tr>
            </thead>
            <tbody>
              {rows.map(c => (
                <tr
                  key={c.id}
                  className="clickable"
                  onClick={() => navigate(`/co/${encodeURIComponent(c.coNumber)}`)}
                  onDoubleClick={() => navigate(`/co/${encodeURIComponent(c.coNumber)}`)}
                  title="Nhấp để mở không gian chi tiết hồ sơ C/O toàn trang"
                >
                  <td className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{c.coNumber}</td>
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
                      <button type="button" className="btn ghost xs" onClick={() => navigate(`/co/${encodeURIComponent(c.coNumber)}`)}>Chi tiết</button>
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
    </>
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

  useVinaPageExport({
    title: 'Nhật ký Chuỗi Sự kiện EPCIS 2.0 (Hash Chain)',
    onExportExcel: () => api.exportTableExcel({
      title: 'Nhật ký Sự kiện EPCIS CTE',
      fileName: 'MiniOrigin-EPCIS.xlsx',
      headers: ['Mã lô', 'Sản phẩm', 'BizStep', 'Sự kiện CTE', 'Địa điểm GLN', 'Thời gian', 'Người thực hiện', 'SHA256 Hash'],
      rows: rows.map(e => [e.lotCode, e.productName, e.bizStep, e.cteName, e.gln, fmtDateTime(e.eventTime), e.operator || '', e.eventHash || ''])
    }),
    onExportPdf: () => api.exportTablePdf({
      title: 'NHẬT KÝ CHUỖI SỰ KIỆN EPCIS 2.0 (HASH CHAIN)',
      fileName: 'MiniOrigin-EPCIS.pdf',
      headers: ['Mã lô', 'BizStep', 'Sự kiện CTE', 'Địa điểm GLN', 'Thời gian', 'Người thực hiện'],
      rows: rows.map(e => [e.lotCode, e.bizStep, e.cteName, e.gln || '—', fmtDateTime(e.eventTime), e.operator || '—'])
    })
  }, [rows])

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

  useVinaPageExport({
    title: 'Báo cáo Tiết kiệm Thuế & Độ nhạy RVC (BI)',
    onExportExcel: () => api.exportBiExcel(),
    onExportPdf: () => api.exportBiPdf()
  }, [])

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
