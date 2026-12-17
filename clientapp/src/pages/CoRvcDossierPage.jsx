import React, { useCallback, useEffect, useMemo, useState } from 'react'
import { useOutletContext } from 'react-router-dom'
import { api, fmtDateTime, fmtNum, fmtUsd } from '../api'
import { Badge, Field, Flash, Icon, Modal, Pager } from '../components/Ui'
import {
  VinaAuditDiffDrawer,
  VinaEmptyState,
  VinaFloatingBulkBar,
  VinaKpiStrip,
  VinaListToolbar,
  VinaSavedViewsBar,
  VinaSkeletonTable,
  useVinaPageExport
} from '../vinacore-ui/index.js'

const FTA_FORMS = [
  'Form E (ACFTA)',
  'Form D (ATIGA)',
  'EUR.1 (EVFTA)',
  'CPTPP',
  'Form AK (AKFTA)'
]

const STATUS_META = {
  Draft: { label: 'Nháp', css: 'secondary' },
  Verified: { label: 'Chờ cấp e-C/O', css: 'info' },
  Issued_eCO: { label: 'Đã cấp e-C/O', css: 'success' },
  Rejected_LowRvc: { label: 'Chặn — RVC < 40%', css: 'danger' }
}

const AUDIT_FIELD_LABELS = {
  dossierCode: 'Mã hồ sơ C/O',
  status: 'Trạng thái hồ sơ',
  ecoNumber: 'Số chứng nhận e-C/O',
  sha256Hash: 'Mã băm SHA-256',
  rvcPct: 'Tỷ lệ RVC (%)',
  meetsThreshold: 'Đạt ngưỡng RVC ≥ 40%',
  ctcVerified: 'Xác minh ngoại lệ CTC',
  tariffSavingsUsd: 'Tiền thuế FTA tiết kiệm (USD)'
}

const INITIAL_CALC = {
  fobUsd: 85000,
  vnmUsd: 42500,
  vomUsd: 26500,
  directLaborUsd: 7800,
  overheadUsd: 4600,
  profitUsd: 3600,
  ftaForm: 'Form E (ACFTA)',
  method: 'BuildDown',
  finishedHsCode: '940542',
  nonOriginatingHsCodes: '854141, 850440',
  ctcRule: 'CTH',
  mfnRatePct: 12,
  ftaRatePct: 0,
  thresholdPct: 40
}

const INITIAL_CREATE = {
  ftaForm: 'Form E (ACFTA)',
  exporterName: 'Công ty CP Xuất nhập khẩu VinaOrigin',
  importerCountry: 'Trung Quốc (CN)',
  productName: '',
  hsCode: '940542',
  nonOriginatingHsCodes: '854141, 850440',
  fobUsd: 85000,
  vnmUsd: 42500,
  vomUsd: 26500,
  directLaborUsd: 7800,
  overheadUsd: 4600,
  profitUsd: 3600,
  method: 'BuildDown',
  ctcRule: 'CTH',
  ctcVerified: false,
  mfnRatePct: 12,
  ftaRatePct: 0,
  autoVerify: true,
  notes: ''
}

export function CoRvcDossierPage() {
  const outlet = useOutletContext()
  const parentFlash = outlet?.flash

  const [summary, setSummary] = useState(null)
  const [dossiers, setDossiers] = useState([])
  const [loading, setLoading] = useState(true)
  const [localMsg, setLocalMsg] = useState(null)

  // Filters & pagination
  const [search, setSearch] = useState('')
  const [ftaFilter, setFtaFilter] = useState('ALL')
  const [statusFilter, setStatusFilter] = useState('ALL')
  const [meetsFilter, setMeetsFilter] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)

  // Selection for VinaFloatingBulkBar
  const [selectedIds, setSelectedIds] = useState([])
  const [batchBusy, setBatchBusy] = useState(false)
  const [actionBusyId, setActionBusyId] = useState(null)

  // Interactive RVC Calculator
  const [calcOpen, setCalcOpen] = useState(true)
  const [calcInput, setCalcInput] = useState(INITIAL_CALC)
  const [calcResult, setCalcResult] = useState(null)
  const [calcBusy, setCalcBusy] = useState(false)

  // Create modal & Audit Diff Drawer
  const [createOpen, setCreateOpen] = useState(false)
  const [createForm, setCreateForm] = useState(INITIAL_CREATE)
  const [createBusy, setCreateBusy] = useState(false)
  const [auditDossier, setAuditDossier] = useState(null)

  const notify = useCallback((ok, text) => {
    setLocalMsg({ ok, text })
    if (typeof parentFlash === 'function') parentFlash(ok, text)
  }, [parentFlash])

  const loadData = useCallback(async () => {
    setLoading(true)
    try {
      const params = {}
      if (search.trim()) params.q = search.trim()
      if (ftaFilter && ftaFilter !== 'ALL') params.ftaForm = ftaFilter
      if (statusFilter && statusFilter !== 'ALL') params.status = statusFilter
      if (meetsFilter === 'true' || meetsFilter === 'false') params.meetsThreshold = meetsFilter

      const res = await api.coRvcDossiers(params)
      const list = res.data?.items || []
      setDossiers(list)
      if (res.data?.summary) {
        setSummary(res.data.summary)
      } else {
        const s = await api.coRvcSummary()
        setSummary(s.data)
      }
      setSelectedIds(prev => prev.filter(id => list.some(item => item.id === id)))
    } catch (e) {
      notify(false, e.message || 'Không thể tải danh sách hồ sơ C/O & RVC.')
    } finally {
      setLoading(false)
    }
  }, [search, ftaFilter, statusFilter, meetsFilter, notify])

  useEffect(() => {
    loadData()
  }, [loadData])

  useEffect(() => {
    setPage(1)
  }, [search, ftaFilter, statusFilter, meetsFilter])

  const runCalculate = useCallback(async (payload) => {
    const src = payload || calcInput
    if (Number(src.fobUsd) <= 0) return
    setCalcBusy(true)
    try {
      const res = await api.coRvcCalculate({
        fobUsd: Number(src.fobUsd) || 0,
        vnmUsd: Number(src.vnmUsd) || 0,
        vomUsd: Number(src.vomUsd) || 0,
        directLaborUsd: Number(src.directLaborUsd) || 0,
        overheadUsd: Number(src.overheadUsd) || 0,
        profitUsd: Number(src.profitUsd) || 0,
        ftaForm: src.ftaForm,
        method: src.method,
        finishedHsCode: src.finishedHsCode,
        nonOriginatingHsCodes: src.nonOriginatingHsCodes,
        ctcRule: src.ctcRule,
        mfnRatePct: src.mfnRatePct === '' ? null : Number(src.mfnRatePct),
        ftaRatePct: src.ftaRatePct === '' ? null : Number(src.ftaRatePct),
        thresholdPct: Number(src.thresholdPct) || 40
      })
      setCalcResult(res.data)
    } catch (e) {
      notify(false, e.message || 'Lỗi tính tỷ lệ xuất xứ RVC.')
    } finally {
      setCalcBusy(false)
    }
  }, [calcInput, notify])

  useEffect(() => {
    const t = setTimeout(() => {
      runCalculate(calcInput)
    }, 220)
    return () => clearTimeout(t)
  }, [calcInput, runCalculate])

  // Export registration for topbar Excel/PDF buttons
  const buildExportPayload = useCallback(() => ({
    title: 'Bảng tính Tỷ lệ Xuất xứ RVC & Hồ sơ e-C/O đa FTA (NĐ 31/2018/NĐ-CP)',
    fileName: 'MiniOrigin-CO-RVC-Dossiers',
    headers: [
      'Mã hồ sơ',
      'Số e-C/O',
      'Mẫu FTA',
      'Hàng hóa xuất khẩu',
      'Mã HS 6 số',
      'FOB (USD)',
      'VNM (USD)',
      'RVC (%)',
      'Đạt ≥40%',
      'CTC',
      'Tiết kiệm thuế (USD)',
      'Trạng thái'
    ],
    rows: dossiers.map(d => [
      d.dossierCode,
      d.ecoNumber || '—',
      d.ftaForm,
      d.productName,
      d.hsCode,
      String(d.fobUsd),
      String(d.vnmUsd),
      `${Number(d.rvcPct || 0).toFixed(2)}%`,
      d.meetsThreshold ? 'Đạt' : 'Chưa đạt',
      `${d.ctcRule}${d.ctcVerified ? ' (Đã xác minh)' : ''}`,
      String(d.tariffSavingsUsd),
      STATUS_META[d.status]?.label || d.status
    ])
  }), [dossiers])

  useVinaPageExport({
    title: 'Tính RVC & Hồ sơ e-C/O',
    onExportExcel: () => api.exportTableExcel({ ...buildExportPayload(), fileName: 'MiniOrigin-CO-RVC.xlsx' }),
    onExportPdf: () => api.exportTablePdf({ ...buildExportPayload(), fileName: 'MiniOrigin-CO-RVC.pdf' })
  })

  // Pagination slice
  const totalPages = Math.max(1, Math.ceil(dossiers.length / pageSize))
  const safePage = Math.min(page, totalPages)
  const pagedItems = useMemo(() => {
    const start = (safePage - 1) * pageSize
    return dossiers.slice(start, start + pageSize)
  }, [dossiers, safePage, pageSize])

  const allOnPageSelected = pagedItems.length > 0 && pagedItems.every(d => selectedIds.includes(d.id))

  const toggleRow = (id) => {
    setSelectedIds(prev => (prev.includes(id) ? prev.filter(x => x !== id) : [...prev, id]))
  }

  const toggleAllOnPage = () => {
    if (allOnPageSelected) {
      setSelectedIds(prev => prev.filter(id => !pagedItems.some(d => d.id === id)))
    } else {
      const merged = new Set([...selectedIds, ...pagedItems.map(d => d.id)])
      setSelectedIds(Array.from(merged))
    }
  }

  const handleIssueEco = async (dossier) => {
    setActionBusyId(dossier.id)
    try {
      const res = await api.issueCoRvcEco(dossier.id, {
        note: `Cấp e-C/O trực tiếp trên màn hình RVC & e-C/O (${dossier.ftaForm}).`
      })
      const issued = res.data?.dossier
      notify(true, `Đã cấp thành công e-C/O ${res.data?.ecoNumber} (SHA-256: ${String(res.data?.sha256Hash || '').slice(0, 12)}...).`)
      await loadData()
      if (issued) setAuditDossier(issued)
    } catch (e) {
      notify(false, e.message || 'Không thể cấp e-C/O cho hồ sơ này.')
    } finally {
      setActionBusyId(null)
    }
  }

  const handleVerifyCtc = async (dossier) => {
    setActionBusyId(dossier.id)
    try {
      const res = await api.verifyCoRvcCtc(dossier.id, {
        verified: true,
        ctcRule: dossier.ctcRule && dossier.ctcRule !== 'None' ? dossier.ctcRule : 'CTH',
        note: `Xác minh chuyển đổi mã số hàng hóa (${dossier.ctcRule || 'CTH'}) hợp lệ theo NĐ 31/2018/NĐ-CP.`
      })
      notify(true, `Đã xác minh ngoại lệ CTC cho hồ sơ ${dossier.dossierCode}. Có thể cấp e-C/O ngay.`)
      await loadData()
      if (res.data?.dossier) setAuditDossier(res.data.dossier)
    } catch (e) {
      notify(false, e.message || 'Xác minh CTC thất bại.')
    } finally {
      setActionBusyId(null)
    }
  }

  const handleBatchIssue = async () => {
    if (selectedIds.length === 0) return
    setBatchBusy(true)
    try {
      const res = await api.batchIssueCoRvcEco({
        ids: selectedIds,
        note: 'Cấp e-C/O hàng loạt từ thanh tác vụ nhanh'
      })
      const d = res.data || {}
      const issuedCnt = d.issuedCount || 0
      const skippedCnt = d.skippedCount || 0
      if (issuedCnt > 0) {
        notify(true, `Cấp e-C/O hàng loạt hoàn tất: Đã cấp ${issuedCnt} hồ sơ${skippedCnt > 0 ? `, bỏ qua ${skippedCnt} hồ sơ (RVC < 40% hoặc đã cấp)` : ''}.`)
      } else {
        notify(false, `Không có hồ sơ nào đủ điều kiện cấp (bỏ qua ${skippedCnt} hồ sơ do RVC < 40% chưa xác minh CTC hoặc đã cấp e-C/O).`)
      }
      setSelectedIds([])
      await loadData()
    } catch (e) {
      notify(false, e.message || 'Lỗi cấp e-C/O hàng loạt.')
    } finally {
      setBatchBusy(false)
    }
  }

  const openCreateFromCalculator = () => {
    setCreateForm({
      ...INITIAL_CREATE,
      ftaForm: calcInput.ftaForm,
      hsCode: calcInput.finishedHsCode || '940542',
      nonOriginatingHsCodes: calcInput.nonOriginatingHsCodes || '',
      fobUsd: Number(calcInput.fobUsd) || 0,
      vnmUsd: Number(calcInput.vnmUsd) || 0,
      vomUsd: Number(calcInput.vomUsd) || 0,
      directLaborUsd: Number(calcInput.directLaborUsd) || 0,
      overheadUsd: Number(calcInput.overheadUsd) || 0,
      profitUsd: Number(calcInput.profitUsd) || 0,
      method: calcInput.method,
      ctcRule: calcInput.ctcRule,
      ctcVerified: Boolean(calcResult?.ctcCheck?.passed),
      mfnRatePct: Number(calcInput.mfnRatePct) || 12,
      ftaRatePct: Number(calcInput.ftaRatePct) || 0
    })
    setCreateOpen(true)
  }

  const handleCreateSubmit = async (e) => {
    e.preventDefault()
    if (!createForm.productName.trim()) {
      notify(false, 'Vui lòng nhập tên hàng hóa xuất khẩu.')
      return
    }
    setCreateBusy(true)
    try {
      const res = await api.createCoRvcDossier({
        ...createForm,
        fobUsd: Number(createForm.fobUsd) || 0,
        vnmUsd: Number(createForm.vnmUsd) || 0,
        vomUsd: Number(createForm.vomUsd) || 0,
        directLaborUsd: Number(createForm.directLaborUsd) || 0,
        overheadUsd: Number(createForm.overheadUsd) || 0,
        profitUsd: Number(createForm.profitUsd) || 0,
        mfnRatePct: Number(createForm.mfnRatePct) || 0,
        ftaRatePct: Number(createForm.ftaRatePct) || 0
      })
      const created = res.data
      notify(true, `Đã tạo hồ sơ ${created.dossierCode} — RVC ${Number(created.rvcPct).toFixed(2)}% (${created.meetsThreshold ? 'Đạt chuẩn ≥ 40%' : 'Dưới ngưỡng 40%'}).`)
      setCreateOpen(false)
      setCreateForm(INITIAL_CREATE)
      await loadData()
    } catch (err) {
      notify(false, err.message || 'Không thể tạo hồ sơ C/O mới.')
    } finally {
      setCreateBusy(false)
    }
  }

  const kpiItems = useMemo(() => {
    const s = summary || {}
    return [
      {
        key: 'all',
        label: 'Tổng hồ sơ C/O',
        value: fmtNum(s.totalDossiers ?? dossiers.length),
        subtext: `${s.issuedCount ?? 0} đã cấp e-C/O · ${s.rejectedLowRvcCount ?? 0} RVC thấp`,
        tone: 'brand',
        active: statusFilter === 'ALL' && ftaFilter === 'ALL' && !meetsFilter,
        onClick: () => {
          setStatusFilter('ALL')
          setFtaFilter('ALL')
          setMeetsFilter('')
          setSearch('')
        }
      },
      {
        key: 'meets',
        label: 'Tỷ lệ đạt chuẩn RVC ≥ 40%',
        value: `${Number(s.meetsRvcRatePct ?? 0).toFixed(1)}%`,
        delta: `${s.meetsRvcCount ?? 0}/${s.totalDossiers ?? 0} hồ sơ`,
        deltaType: Number(s.meetsRvcRatePct ?? 0) >= 60 ? 'up' : 'down',
        subtext: 'Theo NĐ 31/2018/NĐ-CP',
        tone: 'success',
        active: meetsFilter === 'true',
        onClick: () => {
          setMeetsFilter(cur => (cur === 'true' ? '' : 'true'))
          setStatusFilter('ALL')
        }
      },
      {
        key: 'savings',
        label: 'Thuế ưu đãi FTA tiết kiệm',
        value: fmtUsd(s.totalTariffSavingsUsd ?? 0),
        subtext: `Trên tổng FOB ${fmtUsd(s.totalFobUsd ?? 0)}`,
        tone: 'info'
      },
      {
        key: 'pending',
        label: 'Hồ sơ chờ duyệt cấp e-C/O',
        value: fmtNum(s.pendingIssueCount ?? 0),
        subtext: 'Nháp & Đã xác minh cần phát hành',
        tone: 'warning',
        active: statusFilter === 'Verified',
        onClick: () => {
          setStatusFilter(cur => (cur === 'Verified' ? 'ALL' : 'Verified'))
          setMeetsFilter('')
        }
      }
    ]
  }, [summary, dossiers.length, statusFilter, ftaFilter, meetsFilter])

  const savedViewFilters = useMemo(() => ({
    q: search,
    ftaForm: ftaFilter === 'ALL' ? '' : ftaFilter,
    status: statusFilter === 'ALL' ? '' : statusFilter,
    meetsThreshold: meetsFilter
  }), [search, ftaFilter, statusFilter, meetsFilter])

  const defaultViews = useMemo(() => [
    { id: 'v_meets', name: 'Đạt RVC ≥ 40%', filters: { meetsThreshold: 'true' }, count: summary?.meetsRvcCount },
    { id: 'v_verified', name: 'Chờ cấp e-C/O', filters: { status: 'Verified' } },
    { id: 'v_low', name: 'Cảnh báo RVC < 40%', filters: { status: 'Rejected_LowRvc' }, count: summary?.rejectedLowRvcCount },
    { id: 'v_issued', name: 'Đã cấp e-C/O', filters: { status: 'Issued_eCO' }, count: summary?.issuedCount },
    { id: 'v_fe', name: 'Form E (ACFTA)', filters: { ftaForm: 'Form E (ACFTA)' } },
    { id: 'v_evfta', name: 'EUR.1 (EVFTA)', filters: { ftaForm: 'EUR.1 (EVFTA)' } }
  ], [summary])

  const ftaFilterPills = useMemo(() => [
    {
      key: 'ALL',
      label: 'Tất cả FTA',
      count: summary?.totalDossiers,
      active: ftaFilter === 'ALL',
      onClick: () => setFtaFilter('ALL')
    },
    ...FTA_FORMS.map(form => {
      const stat = summary?.byFtaForm?.find(x => x.ftaForm === form)
      return {
        key: form,
        label: form,
        count: stat?.count,
        active: ftaFilter === form,
        onClick: () => setFtaFilter(form)
      }
    })
  ], [ftaFilter, summary])

  return (
    <div style={{ maxWidth: '100%', minWidth: 0 }}>
      <Flash msg={localMsg} />

      <div style={{ marginBottom: 14 }}>
        <VinaKpiStrip items={kpiItems} loading={loading && !summary} />
      </div>

      {/* Interactive RVC Build-Down / Build-Up Calculator & Multi-FTA Comparison */}
      <section className="card" aria-label="Máy tính RVC và so sánh ưu đãi thuế FTA">
        <div className="card-header">
          <div>
            <h2 className="card-title" style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
              <Icon name="sliders" size={16} />
              Máy tính Tỷ lệ Xuất xứ RVC (Build-Down / Build-Up) &amp; So sánh Ưu đãi Thuế FTA
            </h2>
            <div className="muted">
              Căn cứ Nghị định 31/2018/NĐ-CP · Công thức Build-Down: (FOB − VNM) / FOB × 100 · Build-Up: (VOM + Nhân công + Chi phí chung + Lợi nhuận) / FOB × 100 · Đối chiếu CTC (CC / CTH / CTSH).
            </div>
          </div>
          <div className="row">
            <button type="button" className="btn ghost sm" onClick={() => setCalcOpen(o => !o)}>
              {calcOpen ? 'Thu gọn máy tính' : 'Mở máy tính RVC'}
            </button>
            <button type="button" className="btn sm" onClick={openCreateFromCalculator}>
              <Icon name="plus" size={14} /> Lưu thành Hồ sơ C/O
            </button>
          </div>
        </div>

        {calcOpen && (
          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(min(100%, 340px), 1fr))', gap: 16 }}>
            {/* Input Panel */}
            <div style={{ display: 'flex', flexDirection: 'column', gap: 12, minWidth: 0 }}>
              <div className="form-grid">
                <Field label="Hiệp định / Mẫu C/O">
                  <select
                    value={calcInput.ftaForm}
                    onChange={e => setCalcInput(prev => ({ ...prev, ftaForm: e.target.value }))}
                  >
                    {FTA_FORMS.map(f => <option key={f} value={f}>{f}</option>)}
                  </select>
                </Field>
                <Field label="Phương pháp tính RVC">
                  <select
                    value={calcInput.method}
                    onChange={e => setCalcInput(prev => ({ ...prev, method: e.target.value }))}
                  >
                    <option value="BuildDown">Gián tiếp (Build-Down)</option>
                    <option value="BuildUp">Trực tiếp (Build-Up)</option>
                  </select>
                </Field>
                <Field label="Trị giá FOB (USD)">
                  <input
                    type="number"
                    min="1"
                    step="0.01"
                    value={calcInput.fobUsd}
                    onChange={e => setCalcInput(prev => ({ ...prev, fobUsd: e.target.value }))}
                  />
                </Field>
                <Field label="NPL không xuất xứ VNM (USD)">
                  <input
                    type="number"
                    min="0"
                    step="0.01"
                    value={calcInput.vnmUsd}
                    onChange={e => setCalcInput(prev => ({ ...prev, vnmUsd: e.target.value }))}
                  />
                </Field>
                <Field label="NPL có xuất xứ VOM (USD)">
                  <input
                    type="number"
                    min="0"
                    step="0.01"
                    value={calcInput.vomUsd}
                    onChange={e => setCalcInput(prev => ({ ...prev, vomUsd: e.target.value }))}
                  />
                </Field>
                <Field label="Nhân công trực tiếp (USD)">
                  <input
                    type="number"
                    min="0"
                    step="0.01"
                    value={calcInput.directLaborUsd}
                    onChange={e => setCalcInput(prev => ({ ...prev, directLaborUsd: e.target.value }))}
                  />
                </Field>
                <Field label="Chi phí chung phân bổ (USD)">
                  <input
                    type="number"
                    min="0"
                    step="0.01"
                    value={calcInput.overheadUsd}
                    onChange={e => setCalcInput(prev => ({ ...prev, overheadUsd: e.target.value }))}
                  />
                </Field>
                <Field label="Lợi nhuận định mức (USD)">
                  <input
                    type="number"
                    min="0"
                    step="0.01"
                    value={calcInput.profitUsd}
                    onChange={e => setCalcInput(prev => ({ ...prev, profitUsd: e.target.value }))}
                  />
                </Field>
              </div>

              <div className="form-grid">
                <Field label="Mã HS thành phẩm (6 số)">
                  <input
                    type="text"
                    value={calcInput.finishedHsCode}
                    onChange={e => setCalcInput(prev => ({ ...prev, finishedHsCode: e.target.value }))}
                    placeholder="VD: 940542"
                  />
                </Field>
                <Field label="Mã HS NPL không xuất xứ (cách dấu phẩy)">
                  <input
                    type="text"
                    value={calcInput.nonOriginatingHsCodes}
                    onChange={e => setCalcInput(prev => ({ ...prev, nonOriginatingHsCodes: e.target.value }))}
                    placeholder="VD: 854141, 850440"
                  />
                </Field>
                <Field label="Quy tắc chuyển đổi mã HS (CTC)">
                  <select
                    value={calcInput.ctcRule}
                    onChange={e => setCalcInput(prev => ({ ...prev, ctcRule: e.target.value }))}
                  >
                    <option value="CC">CC — Chuyển đổi Chương (2 số)</option>
                    <option value="CTH">CTH — Chuyển đổi Nhóm (4 số)</option>
                    <option value="CTSH">CTSH — Chuyển đổi Phân nhóm (6 số)</option>
                    <option value="None">Không kiểm CTC</option>
                  </select>
                </Field>
                <Field label="Thuế MFN (%) / Thuế FTA (%)">
                  <div style={{ display: 'flex', gap: 6 }}>
                    <input
                      type="number"
                      min="0"
                      max="100"
                      step="0.5"
                      aria-label="Thuế suất MFN (%)"
                      value={calcInput.mfnRatePct}
                      onChange={e => setCalcInput(prev => ({ ...prev, mfnRatePct: e.target.value }))}
                    />
                    <input
                      type="number"
                      min="0"
                      max="100"
                      step="0.5"
                      aria-label="Thuế suất FTA (%)"
                      value={calcInput.ftaRatePct}
                      onChange={e => setCalcInput(prev => ({ ...prev, ftaRatePct: e.target.value }))}
                    />
                  </div>
                </Field>
              </div>

              <div className="row">
                <button type="button" className="btn sm" disabled={calcBusy} onClick={() => runCalculate(calcInput)}>
                  {calcBusy ? 'Đang tính...' : 'Tính lại RVC & CTC'}
                </button>
                <button
                  type="button"
                  className="btn ghost sm"
                  onClick={() => setCalcInput({ ...INITIAL_CALC, fobUsd: 60000, vnmUsd: 42000, vomUsd: 10000, directLaborUsd: 4000, overheadUsd: 2200, profitUsd: 1800, finishedHsCode: '730630', nonOriginatingHsCodes: '730619', ctcRule: 'CTH' })}
                >
                  Thử kịch bản RVC &lt; 40%
                </button>
                <button
                  type="button"
                  className="btn gray sm"
                  onClick={() => setCalcInput(INITIAL_CALC)}
                >
                  Khôi phục mẫu chuẩn
                </button>
              </div>
            </div>

            {/* Live Calculation Output Panel */}
            <div style={{ display: 'flex', flexDirection: 'column', gap: 12, minWidth: 0 }}>
              {calcResult ? (
                <>
                  <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(200px, 1fr))', gap: 10 }}>
                    {/* Build-Down Card */}
                    <div
                      className="dl-item"
                      style={{
                        borderColor: calcInput.method === 'BuildDown' ? 'var(--brand)' : 'var(--border)',
                        background: calcInput.method === 'BuildDown' ? 'var(--brand-soft)' : 'var(--surface-subtle)'
                      }}
                    >
                      <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 6 }}>
                        <span className="k">Build-Down (Gián tiếp)</span>
                        <Badge
                          text={calcResult.rvcBuildDownPct >= calcResult.thresholdPct ? 'ĐẠT ≥ 40%' : 'KHÔNG ĐẠT'}
                          css={calcResult.rvcBuildDownPct >= calcResult.thresholdPct ? 'success' : 'danger'}
                        />
                      </div>
                      <div className="mono" style={{ fontSize: 22, fontWeight: 800, marginTop: 4, color: calcResult.rvcBuildDownPct >= calcResult.thresholdPct ? 'var(--ok)' : 'var(--err)' }}>
                        {Number(calcResult.rvcBuildDownPct).toFixed(2)}%
                      </div>
                      <div style={{ height: 7, background: '#e2e8f0', borderRadius: 99, overflow: 'hidden', margin: '6px 0' }}>
                        <div
                          style={{
                            width: `${Math.min(100, Math.max(0, calcResult.rvcBuildDownPct))}%`,
                            height: '100%',
                            background: calcResult.rvcBuildDownPct >= calcResult.thresholdPct ? 'var(--ok)' : 'var(--err)'
                          }}
                        />
                      </div>
                      <div className="muted mono" style={{ fontSize: 11 }}>{calcResult.buildDownFormulaText}</div>
                    </div>

                    {/* Build-Up Card */}
                    <div
                      className="dl-item"
                      style={{
                        borderColor: calcInput.method === 'BuildUp' ? 'var(--brand)' : 'var(--border)',
                        background: calcInput.method === 'BuildUp' ? 'var(--brand-soft)' : 'var(--surface-subtle)'
                      }}
                    >
                      <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 6 }}>
                        <span className="k">Build-Up (Trực tiếp)</span>
                        <Badge
                          text={calcResult.rvcBuildUpPct >= calcResult.thresholdPct ? 'ĐẠT ≥ 40%' : 'KHÔNG ĐẠT'}
                          css={calcResult.rvcBuildUpPct >= calcResult.thresholdPct ? 'success' : 'danger'}
                        />
                      </div>
                      <div className="mono" style={{ fontSize: 22, fontWeight: 800, marginTop: 4, color: calcResult.rvcBuildUpPct >= calcResult.thresholdPct ? 'var(--ok)' : 'var(--err)' }}>
                        {Number(calcResult.rvcBuildUpPct).toFixed(2)}%
                      </div>
                      <div style={{ height: 7, background: '#e2e8f0', borderRadius: 99, overflow: 'hidden', margin: '6px 0' }}>
                        <div
                          style={{
                            width: `${Math.min(100, Math.max(0, calcResult.rvcBuildUpPct))}%`,
                            height: '100%',
                            background: calcResult.rvcBuildUpPct >= calcResult.thresholdPct ? 'var(--ok)' : 'var(--err)'
                          }}
                        />
                      </div>
                      <div className="muted mono" style={{ fontSize: 11 }}>{calcResult.buildUpFormulaText}</div>
                    </div>
                  </div>

                  {/* CTC Verdict + Tariff Savings */}
                  <div
                    className="dl-item"
                    style={{
                      background: calcResult.qualifiedOverall ? 'var(--ok-bg)' : 'var(--err-bg)',
                      borderColor: calcResult.qualifiedOverall ? 'var(--ok-border)' : 'var(--err-border)'
                    }}
                  >
                    <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: 8 }}>
                      <strong style={{ color: calcResult.qualifiedOverall ? '#065f46' : '#991b1b' }}>
                        {calcResult.qualifiedOverall
                          ? `ĐỦ ĐIỀU KIỆN CẤP e-C/O (${calcResult.ftaForm})`
                          : `CHẶN CẤP e-C/O — RVC ${Number(calcResult.effectiveRvcPct).toFixed(2)}% < ${calcResult.thresholdPct}% & CHƯA ĐẠT CTC`}
                      </strong>
                      <span className="badge primary">Tiết kiệm thuế: {fmtUsd(calcResult.tariffSavingsUsd)}</span>
                    </div>
                    <div style={{ fontSize: 12.2, marginTop: 5, color: 'var(--text-secondary)' }}>
                      <strong>Kiểm định CTC ({calcResult.ctcCheck?.rule}):</strong> {calcResult.ctcCheck?.detail}
                    </div>
                  </div>

                  {/* Multi-FTA Comparison Table */}
                  <div className="table-wrap">
                    <table>
                      <thead>
                        <tr>
                          <th>Mẫu FTA</th>
                          <th>Thị trường</th>
                          <th className="right">Ngưỡng</th>
                          <th className="right">MFN → FTA</th>
                          <th className="right">Tiết kiệm thuế</th>
                          <th>Kết quả</th>
                        </tr>
                      </thead>
                      <tbody>
                        {(calcResult.ftaComparisons || []).map(item => (
                          <tr key={item.ftaForm}>
                            <td><strong>{item.ftaForm}</strong></td>
                            <td>{item.market}</td>
                            <td className="right mono">{item.thresholdPct}%</td>
                            <td className="right mono">{item.mfnRatePct}% → {item.ftaRatePct}%</td>
                            <td className="right mono" style={{ fontWeight: 700, color: 'var(--ok)' }}>
                              {fmtUsd(item.tariffSavingsUsd)}
                            </td>
                            <td>
                              <Badge
                                text={item.meetsThreshold ? 'Đạt RVC' : (item.qualifiedOverall ? 'Đạt CTC' : 'Chưa đạt')}
                                css={item.meetsThreshold ? 'success' : (item.qualifiedOverall ? 'info' : 'danger')}
                              />
                            </td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                </>
              ) : (
                <div className="muted">Đang tính toán thông số RVC...</div>
              )}
            </div>
          </div>
        )}
      </section>

      {/* Dossier List Section */}
      <section className="card" aria-label="Danh sách hồ sơ e-C/O đa FTA">
        <div className="card-header" style={{ marginBottom: 10 }}>
          <div>
            <h2 className="card-title">Danh sách Hồ sơ e-C/O đa FTA</h2>
            <div className="muted">
              Hồ sơ có RVC &lt; 40% sẽ bị chặn cấp e-C/O (HTTP 400) trừ khi đã xác minh chuyển đổi mã số hàng hóa CTC.
            </div>
          </div>
          <span className="pill mono">Hiển thị {dossiers.length} hồ sơ</span>
        </div>

        <div style={{ marginBottom: 10 }}>
          <VinaSavedViewsBar
            appCode="miniorigin"
            screenKey="co-rvc-dossiers"
            currentFilters={savedViewFilters}
            defaultViews={defaultViews}
            onApplyView={(f) => {
              setSearch(f?.q || '')
              setFtaFilter(f?.ftaForm || 'ALL')
              setStatusFilter(f?.status || 'ALL')
              setMeetsFilter(f?.meetsThreshold || '')
            }}
            onResetFilters={() => {
              setSearch('')
              setFtaFilter('ALL')
              setStatusFilter('ALL')
              setMeetsFilter('')
            }}
          />
        </div>

        <div style={{ marginBottom: 12 }}>
          <VinaListToolbar
            searchValue={search}
            onSearchChange={setSearch}
            searchPlaceholder="Tìm theo mã hồ sơ, số e-C/O, sản phẩm, mã HS 6 số, doanh nghiệp..."
            filters={ftaFilterPills}
            extra={
              <select
                aria-label="Lọc theo trạng thái hồ sơ"
                value={statusFilter}
                onChange={e => setStatusFilter(e.target.value)}
                style={{ width: 'auto', minWidth: 165, height: 34, padding: '0 10px', fontSize: 12.5 }}
              >
                <option value="ALL">Tất cả trạng thái</option>
                <option value="Draft">Nháp (Draft)</option>
                <option value="Verified">Chờ cấp e-C/O (Verified)</option>
                <option value="Issued_eCO">Đã cấp e-C/O</option>
                <option value="Rejected_LowRvc">Chặn — RVC &lt; 40%</option>
              </select>
            }
            primaryAction={{
              label: 'Lập hồ sơ C/O mới',
              onClick: () => {
                setCreateForm(INITIAL_CREATE)
                setCreateOpen(true)
              }
            }}
          />
        </div>

        {loading ? (
          <VinaSkeletonTable rows={6} columns={8} />
        ) : pagedItems.length === 0 ? (
          <VinaEmptyState
            title="Không tìm thấy hồ sơ C/O phù hợp"
            description="Thử đặt lại bộ lọc tìm kiếm hoặc lập hồ sơ C/O điện tử mới từ công cụ tính RVC."
            action={{
              label: 'Lập hồ sơ C/O mới',
              onClick: () => setCreateOpen(true)
            }}
            secondaryAction={{
              label: 'Đặt lại bộ lọc',
              onClick: () => {
                setSearch('')
                setFtaFilter('ALL')
                setStatusFilter('ALL')
                setMeetsFilter('')
              }
            }}
          />
        ) : (
          <>
            <div className="table-wrap">
              <table>
                <thead>
                  <tr>
                    <th style={{ width: 34 }}>
                      <input
                        type="checkbox"
                        aria-label="Chọn tất cả hồ sơ trên trang"
                        checked={allOnPageSelected}
                        onChange={toggleAllOnPage}
                      />
                    </th>
                    <th>Mã hồ sơ / e-C/O</th>
                    <th>Hàng hóa &amp; Mã HS</th>
                    <th>Mẫu FTA</th>
                    <th className="right">FOB / VNM (USD)</th>
                    <th className="right">RVC (%) &amp; CTC</th>
                    <th className="right">Tiết kiệm thuế</th>
                    <th>Trạng thái</th>
                    <th className="right">Thao tác</th>
                  </tr>
                </thead>
                <tbody>
                  {pagedItems.map(d => {
                    const st = STATUS_META[d.status] || { label: d.status, css: 'secondary' }
                    const isIssued = d.status === 'Issued_eCO'
                    const isBusy = actionBusyId === d.id
                    return (
                      <tr key={d.id}>
                        <td>
                          <input
                            type="checkbox"
                            aria-label={`Chọn hồ sơ ${d.dossierCode}`}
                            checked={selectedIds.includes(d.id)}
                            onChange={() => toggleRow(d.id)}
                          />
                        </td>
                        <td>
                          <div className="mono" style={{ fontWeight: 700 }}>{d.dossierCode}</div>
                          {d.ecoNumber ? (
                            <div className="mono" style={{ fontSize: 11, color: 'var(--ok)' }}>
                              {d.ecoNumber}
                            </div>
                          ) : (
                            <div className="muted" style={{ fontSize: 11 }}>Chưa cấp số e-C/O</div>
                          )}
                          {d.sha256Hash && (
                            <div className="mono muted" style={{ fontSize: 10.5 }} title={`SHA-256: ${d.sha256Hash}`}>
                              SHA256: {d.sha256Hash.slice(0, 12)}…
                            </div>
                          )}
                        </td>
                        <td>
                          <div style={{ fontWeight: 600 }}>{d.productName}</div>
                          <div className="muted" style={{ fontSize: 11.5 }}>
                            HS <strong className="mono">{d.hsCode}</strong> · {d.importerCountry}
                          </div>
                          <div className="muted" style={{ fontSize: 11 }}>{d.exporterName}</div>
                        </td>
                        <td>
                          <Badge text={d.ftaForm} css="primary" />
                        </td>
                        <td className="right mono">
                          <div style={{ fontWeight: 700 }}>{fmtUsd(d.fobUsd)}</div>
                          <div className="muted" style={{ fontSize: 11 }}>VNM: {fmtUsd(d.vnmUsd)}</div>
                        </td>
                        <td className="right">
                          <div
                            className="mono"
                            style={{
                              fontWeight: 800,
                              color: d.meetsThreshold ? 'var(--ok)' : 'var(--err)'
                            }}
                          >
                            {Number(d.rvcPct || 0).toFixed(2)}%
                          </div>
                          <div className="muted" style={{ fontSize: 11 }}>
                            {d.calculationMethod === 'BuildUp' ? 'Build-Up' : 'Build-Down'} ·{' '}
                            <span style={{ color: d.ctcVerified ? 'var(--ok)' : 'var(--text-muted)', fontWeight: 600 }}>
                              {d.ctcRule}{d.ctcVerified ? ' ✓' : ''}
                            </span>
                          </div>
                        </td>
                        <td className="right mono">
                          <div style={{ fontWeight: 700, color: 'var(--ok)' }}>{fmtUsd(d.tariffSavingsUsd)}</div>
                          <div className="muted" style={{ fontSize: 11 }}>
                            {d.mfnRatePct}% → {d.ftaRatePct}%
                          </div>
                        </td>
                        <td>
                          <Badge text={st.label} css={st.css} />
                          {d.issuedAtUtc && (
                            <div className="muted" style={{ fontSize: 10.5, marginTop: 2 }}>
                              {fmtDateTime(d.issuedAtUtc)}
                            </div>
                          )}
                        </td>
                        <td className="right">
                          <div className="row" style={{ justifyContent: 'flex-end', gap: 5 }}>
                            {!isIssued && (
                              <button
                                type="button"
                                className={`btn xs ${d.meetsThreshold || d.ctcVerified ? 'success' : 'danger'}`}
                                disabled={isBusy}
                                onClick={() => handleIssueEco(d)}
                                title={
                                  d.meetsThreshold || d.ctcVerified
                                    ? 'Phát hành số e-C/O & ký băm SHA-256'
                                    : 'Hồ sơ RVC < 40% chưa xác minh CTC (nhấn để kiểm chứng cổng chặn)'
                                }
                              >
                                {isBusy ? '...' : 'Cấp e-C/O'}
                              </button>
                            )}
                            {!isIssued && !d.meetsThreshold && !d.ctcVerified && (
                              <button
                                type="button"
                                className="btn ghost xs"
                                disabled={isBusy}
                                onClick={() => handleVerifyCtc(d)}
                                title="Xác minh ngoại lệ chuyển đổi mã số hàng hóa CTC"
                              >
                                Xác minh CTC
                              </button>
                            )}
                            <button
                              type="button"
                              className="btn gray xs"
                              onClick={() => setAuditDossier(d)}
                              title="Xem nhật ký thay đổi & đối chiếu trước/sau"
                            >
                              Nhật ký Diff
                            </button>
                          </div>
                        </td>
                      </tr>
                    )
                  })}
                </tbody>
              </table>
            </div>

            <Pager
              page={safePage}
              pageSize={pageSize}
              totalCount={dossiers.length}
              totalPages={totalPages}
              onPage={setPage}
              onPageSize={sz => {
                setPageSize(sz)
                setPage(1)
              }}
            />
          </>
        )}
      </section>

      {/* Floating Bulk Action Bar */}
      <VinaFloatingBulkBar
        selectedCount={selectedIds.length}
        totalCount={dossiers.length}
        unitLabel="hồ sơ C/O"
        onClearSelection={() => setSelectedIds([])}
        onSelectAll={() => setSelectedIds(dossiers.map(d => d.id))}
        actions={[
          {
            key: 'batch-issue',
            label: 'Cấp e-C/O hàng loạt',
            loadingLabel: 'Đang cấp e-C/O...',
            variant: 'primary',
            loading: batchBusy,
            onClick: handleBatchIssue
          }
        ]}
      />

      {/* Audit Diff Drawer */}
      <VinaAuditDiffDrawer
        open={Boolean(auditDossier)}
        onClose={() => setAuditDossier(null)}
        title={auditDossier ? `Nhật ký Hồ sơ ${auditDossier.dossierCode}` : 'Nhật ký thay đổi'}
        subtitle={
          auditDossier
            ? `${auditDossier.productName} · ${auditDossier.ftaForm}${auditDossier.ecoNumber ? ` · ${auditDossier.ecoNumber}` : ''}`
            : ''
        }
        entries={auditDossier?.auditTrail || []}
        fieldLabels={AUDIT_FIELD_LABELS}
        initialChangedOnly={false}
      />

      {/* Create New Dossier Modal */}
      {createOpen && (
        <Modal
          title="Lập Hồ sơ C/O & Đánh giá RVC mới (NĐ 31/2018/NĐ-CP)"
          wide
          onClose={() => setCreateOpen(false)}
          footer={
            <>
              <button type="button" className="btn ghost sm" onClick={() => setCreateOpen(false)}>Hủy</button>
              <button type="submit" form="co-rvc-create-form" className="btn sm" disabled={createBusy}>
                {createBusy ? 'Đang lưu...' : 'Tạo & đánh giá hồ sơ'}
              </button>
            </>
          }
        >
          <form id="co-rvc-create-form" onSubmit={handleCreateSubmit} style={{ display: 'flex', flexDirection: 'column', gap: 12 }}>
            <div className="form-grid">
              <Field label="Mẫu chứng nhận FTA *">
                <select
                  value={createForm.ftaForm}
                  onChange={e => setCreateForm(prev => ({ ...prev, ftaForm: e.target.value }))}
                >
                  {FTA_FORMS.map(f => <option key={f} value={f}>{f}</option>)}
                </select>
              </Field>
              <Field label="Doanh nghiệp xuất khẩu">
                <input
                  type="text"
                  value={createForm.exporterName}
                  onChange={e => setCreateForm(prev => ({ ...prev, exporterName: e.target.value }))}
                />
              </Field>
              <Field label="Thị trường nhập khẩu">
                <input
                  type="text"
                  value={createForm.importerCountry}
                  onChange={e => setCreateForm(prev => ({ ...prev, importerCountry: e.target.value }))}
                />
              </Field>
              <Field label="Tên hàng hóa xuất khẩu *">
                <input
                  type="text"
                  required
                  placeholder="VD: Đèn LED nhà xưởng 120W"
                  value={createForm.productName}
                  onChange={e => setCreateForm(prev => ({ ...prev, productName: e.target.value }))}
                />
              </Field>
              <Field label="Mã HS 6 số *">
                <input
                  type="text"
                  required
                  placeholder="VD: 940542"
                  value={createForm.hsCode}
                  onChange={e => setCreateForm(prev => ({ ...prev, hsCode: e.target.value }))}
                />
              </Field>
              <Field label="Mã HS NPL không xuất xứ">
                <input
                  type="text"
                  placeholder="VD: 854141, 850440"
                  value={createForm.nonOriginatingHsCodes}
                  onChange={e => setCreateForm(prev => ({ ...prev, nonOriginatingHsCodes: e.target.value }))}
                />
              </Field>
              <Field label="Trị giá FOB (USD) *">
                <input
                  type="number"
                  min="1"
                  step="0.01"
                  required
                  value={createForm.fobUsd}
                  onChange={e => setCreateForm(prev => ({ ...prev, fobUsd: e.target.value }))}
                />
              </Field>
              <Field label="Giá trị VNM không xuất xứ (USD) *">
                <input
                  type="number"
                  min="0"
                  step="0.01"
                  required
                  value={createForm.vnmUsd}
                  onChange={e => setCreateForm(prev => ({ ...prev, vnmUsd: e.target.value }))}
                />
              </Field>
              <Field label="Giá trị VOM có xuất xứ (USD)">
                <input
                  type="number"
                  min="0"
                  step="0.01"
                  value={createForm.vomUsd}
                  onChange={e => setCreateForm(prev => ({ ...prev, vomUsd: e.target.value }))}
                />
              </Field>
              <Field label="Nhân công trực tiếp (USD)">
                <input
                  type="number"
                  min="0"
                  step="0.01"
                  value={createForm.directLaborUsd}
                  onChange={e => setCreateForm(prev => ({ ...prev, directLaborUsd: e.target.value }))}
                />
              </Field>
              <Field label="Chi phí chung (USD)">
                <input
                  type="number"
                  min="0"
                  step="0.01"
                  value={createForm.overheadUsd}
                  onChange={e => setCreateForm(prev => ({ ...prev, overheadUsd: e.target.value }))}
                />
              </Field>
              <Field label="Lợi nhuận (USD)">
                <input
                  type="number"
                  min="0"
                  step="0.01"
                  value={createForm.profitUsd}
                  onChange={e => setCreateForm(prev => ({ ...prev, profitUsd: e.target.value }))}
                />
              </Field>
              <Field label="Công thức RVC">
                <select
                  value={createForm.method}
                  onChange={e => setCreateForm(prev => ({ ...prev, method: e.target.value }))}
                >
                  <option value="BuildDown">Build-Down (Gián tiếp)</option>
                  <option value="BuildUp">Build-Up (Trực tiếp)</option>
                </select>
              </Field>
              <Field label="Quy tắc CTC">
                <select
                  value={createForm.ctcRule}
                  onChange={e => setCreateForm(prev => ({ ...prev, ctcRule: e.target.value }))}
                >
                  <option value="CC">CC (Chương — 2 số)</option>
                  <option value="CTH">CTH (Nhóm — 4 số)</option>
                  <option value="CTSH">CTSH (Phân nhóm — 6 số)</option>
                  <option value="None">Không áp dụng CTC</option>
                </select>
              </Field>
              <Field label="Thuế MFN (%)">
                <input
                  type="number"
                  min="0"
                  max="100"
                  step="0.5"
                  value={createForm.mfnRatePct}
                  onChange={e => setCreateForm(prev => ({ ...prev, mfnRatePct: e.target.value }))}
                />
              </Field>
              <Field label="Thuế ưu đãi FTA (%)">
                <input
                  type="number"
                  min="0"
                  max="100"
                  step="0.5"
                  value={createForm.ftaRatePct}
                  onChange={e => setCreateForm(prev => ({ ...prev, ftaRatePct: e.target.value }))}
                />
              </Field>
            </div>

            <div className="row" style={{ gap: 16 }}>
              <label style={{ display: 'inline-flex', alignItems: 'center', gap: 6, marginBottom: 0 }}>
                <input
                  type="checkbox"
                  checked={createForm.ctcVerified}
                  onChange={e => setCreateForm(prev => ({ ...prev, ctcVerified: e.target.checked }))}
                />
                <span>Đã xác minh ngoại lệ CTC</span>
              </label>
              <label style={{ display: 'inline-flex', alignItems: 'center', gap: 6, marginBottom: 0 }}>
                <input
                  type="checkbox"
                  checked={createForm.autoVerify}
                  onChange={e => setCreateForm(prev => ({ ...prev, autoVerify: e.target.checked }))}
                />
                <span>Chuyển thẳng trạng thái Chờ cấp e-C/O nếu đạt chuẩn</span>
              </label>
            </div>

            <Field label="Ghi chú thẩm định">
              <textarea
                rows={2}
                value={createForm.notes}
                onChange={e => setCreateForm(prev => ({ ...prev, notes: e.target.value }))}
                placeholder="Ghi chú chứng từ đầu vào, hợp đồng thương mại hoặc vận đơn..."
              />
            </Field>
          </form>
        </Modal>
      )}
    </div>
  )
}

export default CoRvcDossierPage
