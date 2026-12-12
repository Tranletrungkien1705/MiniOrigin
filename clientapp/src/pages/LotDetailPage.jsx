import React, { useCallback, useEffect, useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { api, BIZ_STEPS, fmtDate, fmtDateTime, fmtNum, fmtUsd, parseKde } from '../api'
import { Badge, Field, Flash, Icon, QrImg } from '../components/Ui'
import { openVinaMediaZoom, useVinaPageExport } from '../vinacore-ui/index.js'

export default function LotDetailPage() {
  const { code } = useParams()
  const navigate = useNavigate()
  const isNew = !code || code === 'new'

  const [tab, setTab] = useState('info') // info | epcis | co_qr
  const [l, setL] = useState(null)
  const [glns, setGlns] = useState([])
  const [ctes, setCtes] = useState([])
  const [linkedCos, setLinkedCos] = useState([])
  const [loading, setLoading] = useState(true)
  const [busy, setBusy] = useState(false)
  const [msg, setMsg] = useState(null)

  const [form, setForm] = useState({
    code: '',
    batchNumber: '',
    productName: '',
    hsCode: '',
    unit: 'kg',
    quantity: 100,
    fobUnitValue: 0,
    originGlnId: ''
  })
  const [ev, setEv] = useState({ cteId: '', glnId: '', bizStep: '', operator: '', note: '', kde: {} })
  const [parent, setParent] = useState({ code: '', qty: '' })

  const loadLookups = useCallback(async () => {
    const [gRes, cRes] = await Promise.all([
      api.glns().catch(() => ({ data: [] })),
      api.ctes().catch(() => ({ data: [] }))
    ])
    setGlns(Array.isArray(gRes.data) ? gRes.data : (gRes.data?.items || []))
    setCtes(Array.isArray(cRes.data) ? cRes.data : (cRes.data?.items || []))
  }, [])

  const loadLot = useCallback(async () => {
    if (isNew) {
      setL(null)
      setLoading(false)
      return
    }
    setLoading(true)
    try {
      let targetId = /^\d+$/.test(String(code || '')) ? Number(code) : null
      if (!targetId) {
        const listRes = await api.lots()
        const arr = Array.isArray(listRes.data) ? listRes.data : (listRes.data?.items || [])
        const decoded = decodeURIComponent(String(code || '')).toLowerCase()
        const hit = arr.find(x => String(x.code || '').toLowerCase() === decoded)
        targetId = hit?.id || null
      }
      if (!targetId) {
        setL(null)
        setLoading(false)
        return
      }
      const r = await api.lot(targetId)
      const d = r.data
      setL(d)
      setForm({
        code: d.code || '',
        batchNumber: d.batchNumber || '',
        productName: d.productName || '',
        hsCode: d.hsCode || '',
        unit: d.unit || 'kg',
        quantity: d.quantity ?? 0,
        fobUnitValue: d.fobUnitValue ?? 0,
        originGlnId: d.originGlnId || ''
      })
      const coRes = await api.cos({ q: d.code }).catch(() => ({ data: [] }))
      const coArr = Array.isArray(coRes.data) ? coRes.data : (coRes.data?.items || [])
      setLinkedCos(coArr.filter(x => String(x.lotCode || '').toLowerCase() === String(d.code || '').toLowerCase()))
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    } finally {
      setLoading(false)
    }
  }, [isNew, code])

  useEffect(() => { loadLookups() }, [loadLookups])
  useEffect(() => { loadLot() }, [loadLot])

  useVinaPageExport({
    title: isNew ? 'Tạo lô sản xuất mới' : `Hồ sơ Lô ${l?.code || code}`,
    onExportExcel: () => api.exportTableExcel({
      title: `Hồ sơ Lô GS1 & Sự kiện EPCIS — ${l?.code || 'Mới'}`,
      fileName: `MiniOrigin-Lot-${l?.code || 'new'}.xlsx`,
      headers: ['BizStep', 'Sự kiện CTE', 'Địa điểm GLN', 'Thời gian', 'Người TH', 'SHA-256 Hash'],
      rows: (l?.events || []).map(e => [e.bizStep || '', e.cteName, e.gln || '', fmtDateTime(e.eventTime), e.operator || '', e.eventHash || ''])
    }),
    onExportPdf: () => (l?.id ? api.exportLotCertificatePdf(l.id) : api.exportOriginPdf())
  }, [l, isNew, code])

  const saveLot = async () => {
    if (!form.productName.trim()) { setMsg({ ok: false, text: 'Vui lòng nhập tên sản phẩm.' }); return }
    setBusy(true)
    setMsg(null)
    try {
      const payload = {
        ...form,
        quantity: Number(form.quantity),
        fobUnitValue: Number(form.fobUnitValue || 0),
        originGlnId: form.originGlnId ? Number(form.originGlnId) : null
      }
      if (isNew) {
        const r = await api.createLot(payload)
        const nextKey = r.data?.code || r.data?.lot?.code || r.data?.id || form.code
        setMsg({ ok: true, text: r.data.msg || 'Đã tạo lô sản xuất mới!' })
        if (nextKey) navigate(`/lots/${encodeURIComponent(nextKey)}`, { replace: true })
        else navigate('/lots')
      } else {
        const r = await api.updateLot(l.id, payload)
        setMsg({ ok: true, text: r.data.msg || 'Đã lưu cập nhật thông tin lô!' })
        await loadLot()
      }
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    } finally {
      setBusy(false)
    }
  }

  const setStatus = async (status) => {
    if (!l) return
    setBusy(true)
    try {
      const r = await api.setLotStatus(l.id, status)
      setMsg({ ok: true, text: r.data.msg })
      await loadLot()
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    } finally {
      setBusy(false)
    }
  }

  const addEvent = async () => {
    if (!l || !ev.cteId) return
    setBusy(true)
    try {
      const r = await api.addEvent(l.id, {
        cteId: Number(ev.cteId),
        glnId: ev.glnId ? Number(ev.glnId) : null,
        bizStep: ev.bizStep || null,
        operator: ev.operator,
        note: ev.note,
        kde: ev.kde
      })
      setMsg({ ok: true, text: r.data.msg })
      setEv({ cteId: '', glnId: '', bizStep: '', operator: '', note: '', kde: {} })
      await loadLot()
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    } finally {
      setBusy(false)
    }
  }

  const linkParent = async () => {
    if (!l || !parent.code.trim()) return
    setBusy(true)
    try {
      const r = await api.link(l.id, { parentCode: parent.code, quantity: parent.qty ? Number(parent.qty) : null })
      setMsg({ ok: true, text: r.data.msg })
      setParent({ code: '', qty: '' })
      await loadLot()
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    } finally {
      setBusy(false)
    }
  }

  const cte = ctes.find(c => c.id === Number(ev.cteId))
  const statusSteps = [{ idx: 0, label: 'Đang mở' }, { idx: 1, label: 'Đã xuất' }, { idx: 2, label: 'Đã bán' }]
  const qrUrlText = l ? `${window.location.origin}/trace/${encodeURIComponent(l.code)}` : ''

  return (
    <div data-testid="lot-detail-page">
      <div className="card" style={{ padding: '14px 18px', marginBottom: 14 }}>
        <div className="row" style={{ justifyContent: 'space-between', gap: 10 }}>
          <div className="row" style={{ gap: 10 }}>
            <button type="button" className="btn ghost sm" onClick={() => navigate('/lots')}>
              ← Quản lý Lô sản xuất
            </button>
            <div>
              <div className="row" style={{ gap: 8 }}>
                <h1 className="card-title" style={{ fontSize: 19 }}>
                  {isNew ? 'Tạo Lô sản xuất GS1 mới' : `Lô sản xuất ${l?.code || code}`}
                </h1>
                {l && <Badge text={l.statusText} css={l.status === 0 ? 'primary' : l.status === 1 ? 'info' : l.status === 2 ? 'success' : 'danger'} />}
              </div>
              <div className="muted" style={{ fontSize: 12, marginTop: 2 }}>
                {isNew
                  ? 'Khởi tạo lô sản xuất GS1, gắn địa điểm GLN, đơn giá FOB & mã HS Code'
                  : (l ? `${l.productName}${l.hsCode ? ` · HS ${l.hsCode}` : ''} · ${l.origin || 'Chưa gắn GLN'}` : 'Đang nạp thông tin lô…')}
              </div>
            </div>
          </div>

          <div className="row" style={{ gap: 6 }}>
            {!isNew && l && (
              <>
                {l.status !== 1 && l.status !== 3 && <button type="button" className="btn ghost sm" disabled={busy} onClick={() => setStatus(1)}>Xuất kho</button>}
                {l.status !== 2 && l.status !== 3 && <button type="button" className="btn success sm" disabled={busy} onClick={() => setStatus(2)}>Hoàn tất bán</button>}
                {l.status !== 3 && <button type="button" className="btn danger sm" disabled={busy} onClick={() => setStatus(3)}>Thu hồi lô</button>}
                <button type="button" className="btn ghost sm" onClick={() => api.exportLotCertificatePdf(l.id).catch(e => setMsg({ ok: false, text: e.message }))}>
                  <Icon name="printer" size={14} /> PDF Chứng nhận
                </button>
                <button type="button" className="btn sm" onClick={() => navigate(`/trace/${encodeURIComponent(l.code)}`)}>
                  <Icon name="qr" size={14} /> Phả hệ công khai
                </button>
              </>
            )}
            {isNew && (
              <button type="button" className="btn sm" disabled={busy} onClick={saveLot}>
                <Icon name="plus" size={14} /> {busy ? 'Đang tạo…' : 'Lưu lô sản xuất'}
              </button>
            )}
          </div>
        </div>
      </div>

      <Flash msg={msg} />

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
            <div className="kpi"><div className="kpi-label">Đơn giá / Tổng FOB</div><div className="kpi-val tnum">{fmtUsd((Number(l.fobUnitValue) || 0) * (Number(l.quantity) || 0))}</div><div className="kpi-sub"><span>Đơn giá: {fmtUsd(l.fobUnitValue)}/{l.unit}</span></div></div>
            <div className="kpi"><div className="kpi-label">Chuỗi sự kiện EPCIS</div><div className="kpi-val tnum">{(l.events || []).length} sự kiện</div><div className="kpi-sub"><span>Lô cha: {(l.parents || []).length}</span></div></div>
            <div className="kpi"><div className="kpi-label">Hồ sơ C/O liên kết</div><div className="kpi-val tnum">{linkedCos.length}</div><div className="kpi-sub"><span>Ngày tạo: {fmtDate(l.createdAt)}</span></div></div>
          </div>

          <div className="tabs" role="tablist">
            <button type="button" role="tab" aria-selected={tab === 'info'} className={`tab-btn ${tab === 'info' ? 'active' : ''}`} onClick={() => setTab('info')}>
              1. Thông tin Lô
            </button>
            <button type="button" role="tab" aria-selected={tab === 'epcis'} className={`tab-btn ${tab === 'epcis' ? 'active' : ''}`} onClick={() => setTab('epcis')}>
              2. Dòng sự kiện EPCIS &amp; Phả hệ Lô ({(l.events || []).length})
            </button>
            <button type="button" role="tab" aria-selected={tab === 'co_qr'} className={`tab-btn ${tab === 'co_qr' ? 'active' : ''}`} onClick={() => setTab('co_qr')}>
              3. Liên kết C/O &amp; QR ({linkedCos.length})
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
                  <button type="button" className="btn sm" disabled={busy} onClick={saveLot}>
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
                    <button type="button" className="btn warning sm" disabled={busy || !parent.code.trim()} onClick={linkParent}>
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
                    <button type="button" className="btn sm" onClick={addEvent} disabled={busy || !ev.cteId}>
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
                    <h2 className="card-title">Hồ sơ C/O liên kết với Lô {l.code} ({linkedCos.length})</h2>
                    <div className="muted">Danh sách giấy chứng nhận xuất xứ ưu đãi FTA cấp cho lô hàng này</div>
                  </div>
                  <button type="button" className="btn sm" onClick={() => navigate(`/co/new?lotId=${l.id}`)}>
                    <Icon name="plus" size={14} /> Lập C/O cho lô này
                  </button>
                </div>
                <div className="table-wrap">
                  <table>
                    <thead><tr><th>Số C/O</th><th>Form / FTA</th><th className="right">FOB</th><th className="right">RVC %</th><th>Trạng thái</th><th className="right">Mở</th></tr></thead>
                    <tbody>
                      {linkedCos.map(c => (
                        <tr key={c.id}>
                          <td className="mono"><b>{c.coNumber}</b></td>
                          <td><Badge text={`${c.formType} · ${c.ftaCode}`} css="primary" /></td>
                          <td className="right tnum">{fmtUsd(c.fobTotalValue)}</td>
                          <td className="right tnum" style={{ fontWeight: 700, color: c.calculatedRvcPct >= c.rvcThresholdPct ? 'var(--ok)' : 'var(--err)' }}>{c.calculatedRvcPct}%</td>
                          <td><Badge text={c.statusText} css={c.statusCss} /></td>
                          <td className="right"><Link to={`/co/${encodeURIComponent(c.coNumber)}`} className="btn ghost xs">Chi tiết C/O →</Link></td>
                        </tr>
                      ))}
                      {linkedCos.length === 0 && (
                        <tr><td colSpan={6} className="muted center" style={{ padding: 20 }}>Chưa có hồ sơ C/O nào cho lô này. Nhấn "+ Lập C/O cho lô này" để khởi tạo ngay.</td></tr>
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
                  onClick={() => openVinaMediaZoom({ src: api.qrSvgUrl(qrUrlText), title: `Tem QR Lô ${l.code}`, subtitle: qrUrlText, kind: 'qr', downloadName: `QR-${l.code}.svg` })}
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
