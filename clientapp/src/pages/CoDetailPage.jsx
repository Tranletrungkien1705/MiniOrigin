import React, { useCallback, useEffect, useState } from 'react'
import { Link, useNavigate, useParams, useSearchParams } from 'react-router-dom'
import { api, fmtDate, fmtDateTime, fmtUsd } from '../api'
import { Badge, Field, Flash, Icon } from '../components/Ui'
import { useVinaPageExport } from '../vinacore-ui/index.js'

export default function CoDetailPage() {
  const { coNumber } = useParams()
  const [searchParams] = useSearchParams()
  const navigate = useNavigate()
  const isNew = !coNumber || coNumber === 'new'

  const [tab, setTab] = useState('rvc') // rvc | customs | ecosys
  const [c, setC] = useState(null)
  const [lots, setLots] = useState([])
  const [customsRows, setCustomsRows] = useState([])
  const [bomItems, setBomItems] = useState([])
  const [loading, setLoading] = useState(true)
  const [busy, setBusy] = useState(false)
  const [msg, setMsg] = useState(null)

  // Create form state
  const [createForm, setCreateForm] = useState({
    formType: 'Form E',
    ftaCode: 'ACFTA',
    lotId: '',
    lotCode: '',
    productName: '',
    hsCode: '',
    destinationCountry: 'CN',
    fobTotalValue: 10000,
    vnmTotalValue: 4000,
    vomTotalValue: 6000
  })

  // Workflow states for existing C/O
  const [hsInput, setHsInput] = useState('')
  const [rvc, setRvc] = useState({ fob: 0, vnm: 0, vom: 0, criterion: 'RVC' })
  const [actor, setActor] = useState('')
  const [rejectReason, setRejectReason] = useState('')
  const [dossier, setDossier] = useState({
    commercialInvoice: true,
    packingList: true,
    billOfLading: false,
    bomRvcTable: false,
    supplierDeclaration: false,
    processFlowchart: false
  })
  const [xmlContent, setXmlContent] = useState('')
  const [xmlLoading, setXmlLoading] = useState(false)

  const loadExisting = useCallback(async () => {
    setLoading(true)
    try {
      let targetId = /^\d+$/.test(String(coNumber || '')) ? Number(coNumber) : null
      if (!targetId) {
        const listRes = await api.cos()
        const arr = Array.isArray(listRes.data) ? listRes.data : (listRes.data?.items || [])
        const decoded = decodeURIComponent(String(coNumber || '')).toLowerCase()
        const hit = arr.find(x => String(x.coNumber || '').toLowerCase() === decoded)
        targetId = hit?.id || null
      }
      if (!targetId) {
        setC(null)
        setLoading(false)
        return
      }
      const [coRes, cusRes, prodRes] = await Promise.all([
        api.co(targetId),
        api.customs().catch(() => ({ data: [] })),
        api.products().catch(() => ({ data: [] }))
      ])
      const d = coRes.data
      setC(d)
      setHsInput(d.hsCode || '')
      setRvc({ fob: d.fobTotalValue || 0, vnm: d.vnmTotalValue || 0, vom: d.vomTotalValue || 0, criterion: d.criterionUsed || 'RVC' })
      try {
        const dj = JSON.parse(d.dossierChecklistJson || '{}')
        setDossier({
          commercialInvoice: !!dj.commercialInvoice,
          packingList: !!dj.packingList,
          billOfLading: !!dj.billOfLading,
          bomRvcTable: !!dj.bomRvcTable,
          supplierDeclaration: !!dj.supplierDeclaration,
          processFlowchart: !!dj.processFlowchart
        })
      } catch { /* ignore */ }

      const allCus = Array.isArray(cusRes.data) ? cusRes.data : (cusRes.data?.items || [])
      setCustomsRows(allCus.filter(x =>
        (d.id && x.coCertificateId === d.id) ||
        (d.coNumber && String(x.coNumber || '').toLowerCase() === String(d.coNumber).toLowerCase())
      ))

      const allProds = Array.isArray(prodRes.data) ? prodRes.data : (prodRes.data?.items || [])
      const matchedProd = allProds.find(p =>
        (d.hsCode && p.hsCode === d.hsCode) ||
        (d.productName && String(p.name || '').toLowerCase() === String(d.productName).toLowerCase())
      )
      if (matchedProd?.id) {
        const bRes = await api.productBom(matchedProd.id).catch(() => ({ data: [] }))
        setBomItems(Array.isArray(bRes.data) ? bRes.data : (bRes.data?.items || []))
      } else {
        setBomItems([])
      }
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    } finally {
      setLoading(false)
    }
  }, [coNumber])

  useEffect(() => {
    if (isNew) {
      setLoading(true)
      api.lots()
        .then(r => {
          const list = Array.isArray(r.data) ? r.data : (r.data?.items || [])
          setLots(list)
          const qLotId = searchParams.get('lotId')
          if (qLotId) {
            const lot = list.find(x => String(x.id) === String(qLotId))
            if (lot) {
              const fob = lot.fobUnitValue > 0 ? Number((lot.fobUnitValue * lot.quantity).toFixed(2)) : 10000
              setCreateForm(prev => ({ ...prev, lotId: lot.id, lotCode: lot.code, productName: lot.productName, hsCode: lot.hsCode || '', fobTotalValue: fob }))
            }
          }
        })
        .catch(() => {})
        .finally(() => setLoading(false))
    } else {
      loadExisting()
    }
  }, [isNew, loadExisting, searchParams])

  const loadXml = useCallback(async (coId) => {
    if (!coId) return
    setXmlLoading(true)
    try {
      const text = await api.getCoEcosysXml(coId)
      setXmlContent(text)
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    } finally {
      setXmlLoading(false)
    }
  }, [])

  useEffect(() => {
    if (!isNew && tab === 'ecosys' && c?.id && !xmlContent) {
      loadXml(c.id)
    }
  }, [isNew, tab, c?.id, xmlContent, loadXml])

  useVinaPageExport({
    title: isNew ? 'Lập hồ sơ C/O mới' : `Hồ sơ C/O ${c?.coNumber || coNumber}`,
    onExportExcel: () => api.exportTableExcel({
      title: `Hồ sơ Chứng nhận Xuất xứ C/O — ${c?.coNumber || 'Mới'}`,
      fileName: `MiniOrigin-CO-${c?.coNumber || 'new'}.xlsx`,
      headers: ['Hạng mục', 'Giá trị'],
      rows: c ? [
        ['Số C/O', c.coNumber],
        ['Form / FTA', `${c.formType} (${c.ftaCode})`],
        ['Mã lô', c.lotCode],
        ['Sản phẩm', c.productName],
        ['HS Code', c.hsCode],
        ['Tổng FOB (USD)', c.fobTotalValue],
        ['VNM (USD)', c.vnmTotalValue],
        ['VOM (USD)', c.vomTotalValue],
        ['RVC (%)', `${c.calculatedRvcPct}%`],
        ['Tiết kiệm thuế (USD)', c.dutySavedAmount],
        ['Trạng thái', c.statusText]
      ] : []
    }),
    onExportPdf: () => (c?.id ? api.exportCoCertificatePdf(c.id) : api.exportOriginPdf())
  }, [c, isNew, coNumber])

  const pickLot = (lotId) => {
    const lot = lots.find(x => x.id === Number(lotId))
    if (!lot) { setCreateForm(prev => ({ ...prev, lotId: '' })); return }
    const fob = lot.fobUnitValue > 0 ? Number((lot.fobUnitValue * lot.quantity).toFixed(2)) : createForm.fobTotalValue
    setCreateForm(prev => ({ ...prev, lotId: lot.id, lotCode: lot.code, productName: lot.productName, hsCode: lot.hsCode || '', fobTotalValue: fob }))
  }

  const handleCreate = async () => {
    if (!createForm.lotCode.trim() && !createForm.productName.trim()) {
      setMsg({ ok: false, text: 'Cần chọn lô hoặc nhập tên sản phẩm.' })
      return
    }
    setBusy(true)
    setMsg(null)
    try {
      const r = await api.createCo({
        ...createForm,
        lotId: createForm.lotId ? Number(createForm.lotId) : null,
        fobTotalValue: Number(createForm.fobTotalValue),
        vnmTotalValue: Number(createForm.vnmTotalValue),
        vomTotalValue: Number(createForm.vomTotalValue)
      })
      const nextKey = r.data?.coNumber || r.data?.id
      setMsg({ ok: true, text: `Đã khởi tạo hồ sơ C/O ${nextKey}!` })
      navigate(`/co/${encodeURIComponent(nextKey)}`, { replace: true })
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    } finally {
      setBusy(false)
    }
  }

  const runAction = async (fn) => {
    setBusy(true)
    try {
      const r = await fn()
      setMsg({ ok: true, text: r.data.msg })
      setXmlContent('')
      const nextCoNumber = r.data?.cert?.coNumber
      const isNumericParam = /^\d+$/.test(String(coNumber || ''))
      if (nextCoNumber && !isNumericParam && decodeURIComponent(String(coNumber || '')) !== nextCoNumber) {
        navigate(`/co/${encodeURIComponent(nextCoNumber)}`, { replace: true })
        return
      }
      await loadExisting()
    } catch (e) {
      setMsg({ ok: false, text: e.message })
      await loadExisting()
    } finally {
      setBusy(false)
    }
  }

  const steps = ['Draft', 'HS Verified', 'RVC >=40%', 'Approved', 'Issued']
  const curIdx = c ? (c.status <= 4 ? c.status : 1) : 0
  const previewRvc = Number(rvc.fob) > 0 ? (((Number(rvc.fob) - Number(rvc.vnm)) / Number(rvc.fob)) * 100).toFixed(2) : '0.00'

  return (
    <div data-testid="co-detail-page">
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
                  ? 'Khởi tạo hồ sơ C/O Form E / Form D / RCEP / EVFTA, xác minh HS Code, tính RVC >=40% & xuất XML ECOSYS'
                  : (c ? `Lô ${c.lotCode} · ${c.productName} · Thị trường: ${c.destinationCountry}` : 'Đang nạp hồ sơ C/O…')}
              </div>
            </div>
          </div>

          {isNew ? (
            <button type="button" className="btn sm" disabled={busy} onClick={handleCreate}>
              <Icon name="plus" size={14} /> {busy ? 'Đang khởi tạo…' : 'Khởi tạo hồ sơ C/O'}
            </button>
          ) : c && (
            <div className="row" style={{ gap: 6 }}>
              <button type="button" className="btn ghost sm" onClick={() => { setTab('ecosys'); loadXml(c.id) }}>
                <Icon name="file" size={14} /> XML ECOSYS
              </button>
              <button type="button" className="btn ghost sm" onClick={() => api.exportCoDossierPdf(c.id).catch(e => setMsg({ ok: false, text: e.message }))}>
                <Icon name="printer" size={14} /> Hồ sơ PDF
              </button>
              <button type="button" className="btn sm" onClick={() => api.exportCoCertificatePdf(c.id).catch(e => setMsg({ ok: false, text: e.message }))}>
                <Icon name="printer" size={14} /> In C/O PDF
              </button>
            </div>
          )}
        </div>
      </div>

      <Flash msg={msg} />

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
                const fta = ft === 'Form D' ? 'ATIGA' : ft === 'Form RCEP' ? 'RCEP' : ft.includes('EUR') ? 'EVFTA' : 'ACFTA'
                setCreateForm({ ...createForm, formType: ft, ftaCode: fta })
              }}>
                <option value="Form E">Form E (ACFTA)</option>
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
              <div className="kpi-label">Hàm lượng RVC thực tế</div>
              <div className="kpi-val tnum" style={{ color: c.calculatedRvcPct >= c.rvcThresholdPct ? 'var(--ok)' : 'var(--err)' }}>{c.calculatedRvcPct}%</div>
              <div className="kpi-sub"><span>Ngưỡng {c.formType}: &ge;{c.rvcThresholdPct}%</span></div>
            </div>
            <div className="kpi">
              <div className="kpi-label">Tiết kiệm thuế NK ước tính</div>
              <div className="kpi-val tnum" style={{ color: 'var(--ok)' }}>{fmtUsd(c.dutySavedAmount)}</div>
              <div className="kpi-sub"><span>MFN {c.mfnDutyRatePct}% → FTA {c.ftaDutyRatePct}%</span></div>
            </div>
          </div>

          {/* 3 Full-Width Tabs */}
          <div className="tabs" role="tablist">
            <button type="button" role="tab" aria-selected={tab === 'rvc'} className={`tab-btn ${tab === 'rvc' ? 'active' : ''}`} onClick={() => setTab('rvc')}>
              1. Tính toán RVC/VNM/VOM &amp; BOM xuất xứ
            </button>
            <button type="button" role="tab" aria-selected={tab === 'customs'} className={`tab-btn ${tab === 'customs' ? 'active' : ''}`} onClick={() => setTab('customs')}>
              2. Tờ khai Hải quan &amp; Chứng từ ({customsRows.length})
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
                  {c.lotCode && <Link to={`/lots/${encodeURIComponent(c.lotCode)}`} className="btn ghost xs">Mở Lô {c.lotCode} →</Link>}
                </div>
                <div className="row" style={{ alignItems: 'flex-end' }}>
                  <Field label="Mã HS Code (tối thiểu 6 chữ số)">
                    <input value={hsInput} onChange={e => setHsInput(e.target.value)} placeholder="VD: 9405.21.90" />
                  </Field>
                  <Field label="Chuyên viên xác minh">
                    <input value={actor} onChange={e => setActor(e.target.value)} placeholder="Chuyên viên XNK" />
                  </Field>
                  <button type="button" className="btn sm" disabled={busy || c.status >= 3} onClick={() => runAction(() => api.verifyCoHs(c.id, { hsCode: hsInput, actor }))}>
                    Xác minh HS Code
                  </button>
                </div>
                {c.verifiedBy && <div className="muted" style={{ marginTop: 8 }}>Đã xác minh bởi: <strong>{c.verifiedBy}</strong> ({fmtDateTime(c.verifiedAt)})</div>}
              </div>

              <div className="card">
                <div className="card-header">
                  <div>
                    <h2 className="card-title">Bước 2: Tính Hàm lượng Giá trị Khu vực — RVC = ((FOB - VNM) / FOB) &times; 100%</h2>
                    <div className="muted">Cập nhật FOB, VNM (nguyên liệu nhập khẩu không xuất xứ), VOM (nguyên liệu có xuất xứ)</div>
                  </div>
                  <div className="tnum" style={{ fontSize: 14 }}>
                    Dự tính Build-Down: <strong style={{ color: Number(previewRvc) >= c.rvcThresholdPct ? 'var(--ok)' : 'var(--err)' }}>{previewRvc}%</strong>
                    <span className="muted"> (Ngưỡng &ge;{c.rvcThresholdPct}%)</span>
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
                      <option value="RVC">RVC (&ge;{c.rvcThresholdPct}%)</option>
                      <option value="WO">WO (Xuất xứ thuần túy)</option>
                      <option value="CTC">CTC / CTH (Chuyển đổi mã HS)</option>
                    </select>
                  </Field>
                </div>
                <div className="row" style={{ justifyContent: 'flex-end', marginTop: 12 }}>
                  <button
                    type="button"
                    className="btn sm"
                    disabled={busy || c.status === 0 || c.status >= 4}
                    onClick={() => runAction(() => api.calcCoRvc(c.id, { fobTotalValue: Number(rvc.fob), vnmTotalValue: Number(rvc.vnm), vomTotalValue: Number(rvc.vom), criterion: rvc.criterion }))}
                  >
                    Tính &amp; Lưu RVC
                  </button>
                </div>
              </div>

              <div className="card">
                <div className="card-header">
                  <div>
                    <h2 className="card-title">Bảng kê Định mức BOM Xuất xứ ({bomItems.length} cấu phần)</h2>
                    <div className="muted">Đối chiếu nguyên liệu nội địa (VOM) &amp; nhập khẩu (VNM) phục vụ giải trình PSR</div>
                  </div>
                  <Link to="/rvc-simulator" className="btn ghost xs">Mở Mô phỏng RVC đa FTA →</Link>
                </div>
                <div className="table-wrap">
                  <table>
                    <thead><tr><th>Nguyên vật liệu</th><th>Mã HS</th><th>Xuất xứ</th><th>Phân loại</th><th className="right">Giá trị (USD)</th></tr></thead>
                    <tbody>
                      {bomItems.map((b, i) => (
                        <tr key={b.id || i}>
                          <td><b>{b.componentName || '—'}</b></td>
                          <td className="mono">{b.componentHsCode || '—'}</td>
                          <td><span className="pill">{b.originCountryCode || 'VN'}</span></td>
                          <td><Badge text={b.isOriginating ? 'VOM (Có xuất xứ)' : 'VNM (Không xuất xứ)'} css={b.isOriginating ? 'success' : 'warning'} /></td>
                          <td className="right tnum">{fmtUsd(b.unitCost ?? 0)}</td>
                        </tr>
                      ))}
                      {bomItems.length === 0 && (
                        <tr><td colSpan={5} className="muted center" style={{ padding: 18 }}>Sản phẩm chưa khai báo bảng kê BOM chi tiết — sử dụng tổng VNM/VOM ở bảng tính phía trên.</td></tr>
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
                <button type="button" className="btn sm" disabled={busy} onClick={() => runAction(() => api.updateCoDossier(c.id, dossier))}>
                  Lưu Bộ chứng từ &amp; Cập nhật Verification Hash
                </button>
              </div>

              <div className="card">
                <div className="card-header">
                  <div>
                    <h2 className="card-title">Tờ khai Hải quan VNACCS liên kết ({customsRows.length})</h2>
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
                          <td><Badge text={x.coDebtStatus || 'Cleared'} css={x.coDebtStatus === 'Overdue' ? 'danger' : x.coDebtStatus === 'PendingCO' ? 'warning' : 'success'} /></td>
                        </tr>
                      ))}
                      {customsRows.length === 0 && (
                        <tr><td colSpan={6} className="muted center" style={{ padding: 18 }}>Chưa có tờ khai hải quan VNACCS nào liên kết trực tiếp với số C/O hoặc lô này.</td></tr>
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
                      {c.approvedBy ? `Đã phê duyệt bởi ${c.approvedBy} lúc ${fmtDateTime(c.approvedAt)}` : 'Yêu cầu hoàn tất bước Tính RVC (>=40%) để mở khóa phê duyệt.'}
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
                    <button type="button" className="btn warning sm" disabled={busy || c.status !== 2} onClick={() => runAction(() => api.approveCo(c.id, { actor: actor || 'Trưởng phòng XNK' }))}>
                      Bước 3: Phê duyệt C/O
                    </button>
                    <button type="button" className="btn success sm" disabled={busy || c.status !== 3} onClick={() => runAction(() => api.issueCo(c.id, { actor: actor || 'Cán bộ cấp C/O' }))}>
                      Bước 4: Cấp C/O chính thức
                    </button>
                  </div>
                  {c.status < 5 && (
                    <div className="row" style={{ gap: 6 }}>
                      <input style={{ width: 200 }} placeholder="Lý do từ chối / thu hồi..." value={rejectReason} onChange={e => setRejectReason(e.target.value)} />
                      <button type="button" className="btn danger sm" disabled={busy} onClick={() => runAction(() => api.rejectCo(c.id, { reason: rejectReason }))}>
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
                    <button type="button" className="btn ghost sm" disabled={xmlLoading} onClick={() => loadXml(c.id)}>
                      {xmlLoading ? 'Đang tải…' : 'Làm mới XML'}
                    </button>
                    <button type="button" className="btn ghost sm" disabled={!xmlContent} onClick={() => { navigator.clipboard?.writeText(xmlContent); setMsg({ ok: true, text: 'Đã sao chép XML ECOSYS vào clipboard.' }) }}>
                      Copy XML
                    </button>
                    <button
                      type="button"
                      className="btn sm"
                      disabled={!xmlContent}
                      onClick={() => {
                        const blob = new Blob([xmlContent], { type: 'application/xml;charset=utf-8' })
                        const u = URL.createObjectURL(blob)
                        const a = document.createElement('a')
                        a.href = u
                        a.download = `${c.coNumber}-ecosys.xml`
                        a.click()
                        URL.revokeObjectURL(u)
                      }}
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
