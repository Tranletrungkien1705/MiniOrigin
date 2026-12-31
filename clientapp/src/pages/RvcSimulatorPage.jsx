import React, { useEffect, useMemo, useState } from 'react'
import { useLocation, useNavigate, useSearchParams } from 'react-router-dom'
import { api, fmtNum, fmtUsd } from '../api'
import { Icon, Badge, Flash, Field } from '../components/Ui'
import { useVinaPageExport } from '../vinacore-ui/index.js'
import './origin-workspace.css'

// Explicit local reference view. The legacy calculator is not mounted here.
export function originReferenceRoute(pathname, search) {
  let route
  try { route = decodeURIComponent(pathname).toLowerCase() } catch { return false }
  return (route === '/rvc-simulator' || route === '/rvc-simulator/') &&
    new URLSearchParams(search).getAll('view').includes('reference')
}

function referenceViewValid(search) {
  const p = new URLSearchParams(search), view = p.getAll('view'), tab = p.getAll('tab')
  return view.length === 1 && view[0] === 'reference' &&
    (tab.length === 0 || (tab.length === 1 && tab[0] === 'mass-balance'))
}

function blankReference() {
  return { inputKg: '', outputKg: '', scrapKg: '', currency: '', fob: '', vom: '', vnm: '' }
}

function referenceNumber(raw) {
  if (typeof raw !== 'string') return null
  const value = raw.trim()
  if (!/^(?:\d+(?:\.\d+)?|\.\d+)$/.test(value)) return null
  const n = Number(value)
  return Number.isFinite(n) && n >= 0 && n <= Number.MAX_SAFE_INTEGER ? n : null
}

function referenceMath(input) {
  const blank = v => typeof v === 'string' && !v.trim()
  const massBlank = ['inputKg', 'outputKg', 'scrapKg'].every(k => blank(input[k]))
  const amountBlank = ['currency', 'fob', 'vom', 'vnm'].every(k => blank(input[k]))
  const m = [input.inputKg, input.outputKg, input.scrapKg].map(referenceNumber)
  const a = [input.fob, input.vom, input.vnm].map(referenceNumber)
  let mass = null, ratios = null
  if (m.every(n => n !== null) && m[0] > 0) {
    const residual = m[0] - m[1] - m[2], yieldPct = m[1] / m[0] * 100
    if (Number.isFinite(residual) && Number.isFinite(yieldPct)) mass = { residual, yieldPct }
  }
  const currencyRaw = typeof input.currency === 'string' ? input.currency.trim() : ''
  const currency = currencyRaw.toUpperCase()
  if (/^[A-Za-z]{3}$/.test(currencyRaw) && a.every(n => n !== null) && a[0] > 0) {
    const down = (a[0] - a[2]) / a[0] * 100, up = a[1] / a[0] * 100
    if (Number.isFinite(down) && Number.isFinite(up)) ratios = { down, up, currency }
  }
  return { mass, ratios, massState: mass ? 'ready' : massBlank ? 'empty' : 'invalid',
    ratioState: ratios ? 'ready' : amountBlank ? 'empty' : 'invalid' }
}

export function RvcSimulatorPage() {
  const loc = useLocation()
  if (originReferenceRoute(loc.pathname, loc.search))
    return <MassBalanceReference key={loc.key + loc.pathname + loc.search + loc.hash} valid={referenceViewValid(loc.search)} />
  return <LegacyRvcSimulatorPage />
}

function MassBalanceReference({ valid }) {
  useVinaPageExport(null)
  const nav = useNavigate()
  const [draft, setDraft] = useState(blankReference)
  const [result, setResult] = useState(null)
  const edit = (key, val) => { setDraft(prev => ({ ...prev, [key]: val })); setResult(null) }
  const format = n => n.toLocaleString('vi-VN', { maximumFractionDigits: 2 })
  const numberField = (key, label) => (
    <div><label htmlFor={'origin-ref-' + key}>{label}</label>
      <input id={'origin-ref-' + key} inputMode="decimal" value={draft[key]} onChange={e => edit(key, e.target.value)} style={{ width: '100%', minHeight: 44 }} autoComplete="off" />
    </div>
  )
  const legacyPath = '/rvc-simulator?tab=mass-balance'
  if (!valid) return <section className="origin-workspace" data-no-translate="true" data-testid="origin-mass-reference">
    <div className="card ow-state"><h1>Chưa xác minh được chế độ tham chiếu</h1>
      <p>Đường dẫn có chế độ hoặc tab không rõ ràng. Không đọc dữ liệu hay chạy mô phỏng.</p>
      <button type="button" className="btn" onClick={() => nav(legacyPath + '&view=reference', { replace: true })}>Mở bảng tham chiếu</button>
    </div>
  </section>
  return (
    <section className="origin-workspace" data-no-translate="true" data-testid="origin-mass-reference">
      <div className="card">
        <div className="row" style={{ justifyContent: 'space-between', gap: 12 }}>
          <div><h1>Bảng cân bằng khối lượng tham chiếu</h1>
            <p className="muted">Nhập tay số liệu cùng đơn vị khối lượng (kg). Bảng này chỉ tính số học, không kết luận xuất xứ hay điều kiện cấp C/O.</p></div>
          <button className="btn ghost" type="button" onClick={() => nav(legacyPath)}>Về mô phỏng cũ</button>
        </div>
        <div className="ow-hold"><strong>Không gắn với lô hoặc hồ sơ C/O</strong>
          <p>Không lấy số liệu từ hệ thống, không tự điền, không đổi tiền tệ. Dữ liệu chỉ ở màn hình này; kết quả không dùng làm điều kiện cấp chứng nhận.</p></div>
        <form onSubmit={e => { e.preventDefault(); setResult(referenceMath(draft)) }}>
          <h2>Khối lượng đã nhập (kg)</h2>
          <div className="form-grid">
            {numberField('inputKg', 'Đầu vào (kg)')}
            {numberField('outputKg', 'Thành phẩm (kg)')}
            {numberField('scrapKg', 'Phế phẩm (kg)')}
          </div>
          <h2 style={{ marginTop: 20 }}>Tỷ số giá trị tham chiếu (không bắt buộc)</h2>
          <p className="muted">FOB, VOM và VNM tự khai phải cùng đơn vị tiền tệ. Mã tiền tệ là nhãn do bạn nhập, không kiểm định hoặc quy đổi.</p>
          <div className="form-grid">
            <div><label htmlFor="origin-ref-currency">Mã tiền tệ chung</label>
              <input id="origin-ref-currency" value={draft.currency} onChange={e => edit('currency', e.target.value)} placeholder="Ví dụ USD" maxLength={3} autoComplete="off" style={{ width: '100%', minHeight: 44 }} />
            </div>
            {numberField('fob', 'FOB đã nhập')}
            {numberField('vom', 'VOM đã nhập')}
            {numberField('vnm', 'VNM đã nhập')}
          </div>
          <div className="row" style={{ marginTop: 16, gap: 10 }}>
            <button className="btn" type="submit" disabled={Object.values(draft).every(v => !v.trim())}>Tính tham chiếu</button>
            <button className="btn ghost" type="button" onClick={() => { setDraft(blankReference()); setResult(null) }}>Xóa số đã nhập</button>
          </div>
        </form>
      </div>
      <div className="card" aria-live="polite">
        <h2>Kết quả số học</h2>
        {!result ? <p className="muted" role="status">Chưa tính. Hãy nhập số liệu và chọn Tính tham chiếu.</p> : <>
          <h3>Khối lượng</h3>
          {result.mass ? <div className="kpi-grid">
            <div className="kpi"><div className="kpi-label">Chênh lệch đầu vào − thành phẩm − phế phẩm</div><div className="kpi-val" data-testid="mass-residual">{format(result.mass.residual)} kg</div></div>
            <div className="kpi"><div className="kpi-label">Tỷ lệ thành phẩm / đầu vào</div><div className="kpi-val" data-testid="mass-yield">{format(result.mass.yieldPct)}%</div></div>
          </div> : <p className="muted" role="status">{result.massState === 'empty' ? 'Chưa nhập nhóm khối lượng.' : 'Chưa tính được nhóm khối lượng: nhập đủ ba số không âm, đầu vào lớn hơn 0.'}</p>}
          <h3>Tỷ số giá trị</h3>
          {result.ratios ? <>
            <p className="muted">Đơn vị chung tự khai: {result.ratios.currency}. Hai tỷ số dưới đây không phải xác nhận RVC pháp lý.</p>
            <div className="kpi-grid">
              <div className="kpi"><div className="kpi-label">(FOB − VNM) / FOB × 100</div><div className="kpi-val" data-testid="ratio-down">{format(result.ratios.down)}%</div></div>
              <div className="kpi"><div className="kpi-label">VOM / FOB × 100</div><div className="kpi-val" data-testid="ratio-up">{format(result.ratios.up)}%</div></div>
            </div>
          </> : <p className="muted" role="status">{result.ratioState === 'empty' ? 'Chưa nhập nhóm tỷ số giá trị.' : 'Chưa tính được tỷ số: nhập mã tiền tệ chung và đủ ba số không âm, FOB lớn hơn 0.'}</p>}
        </>}
        <p className="muted">Hiển thị tối đa 2 chữ số thập phân. Không có ngưỡng đạt/không đạt, không chuyển sang hồ sơ C/O hay xuất báo cáo từ bảng này.</p>
      </div>
    </section>
  )
}

function LegacyRvcSimulatorPage() {
  const nav = useNavigate()
  const [sp, setSp] = useSearchParams()
  const initialTab = sp.get('tab')
  const [tab, setTabState] = useState(
    initialTab === 'cumulation' || initialTab === 'mass-balance' ? initialTab : 'multi-fta'
  )
  const setTab = (next) => {
    setTabState(next)
    setSp({ tab: next }, { replace: true })
  }
  useEffect(() => {
    const t = sp.get('tab')
    if (t === 'multi-fta' || t === 'cumulation' || t === 'mass-balance') setTabState(t)
  }, [sp])
  const [products, setProducts] = useState([])
  const [ftas, setFtas] = useState([])
  const [lots, setLots] = useState([])
  const [selectedLotId, setSelectedLotId] = useState('')
  const [lotDetail, setLotDetail] = useState(null)
  const [mbInput, setMbInput] = useState({ inputKg: 5000, outputKg: 4500, scrapKg: 420, vomUsd: 3400, vnmUsd: 2180, fobUsd: 5580 })
  const [msg, setMsg] = useState(null)

  // Multi-FTA RVC Engine state
  const [evalReq, setEvalReq] = useState({
    productId: '',
    hsCode: '9405.21.90',
    fobTotal: 22200,
    vnmTotal: '',
    vomTotal: '',
    laborOverheadProfitUsd: 1800,
    importCostShockPct: 0,
    applyCumulation: true
  })
  const [evalRes, setEvalRes] = useState(null)

  // BOM Origin & Cumulation Simulator state
  const [simReq, setSimReq] = useState({
    productId: '',
    ftaCode: 'ACFTA',
    fobUnitOverride: '',
    importCostShockPct: 0,
    laborOverheadProfitUsd: 2.5,
    applyCumulation: true
  })
  const [simRes, setSimRes] = useState(null)

  useEffect(() => {
    Promise.all([api.products(), api.ftas(), api.lots().catch(() => ({ data: [] }))]).then(([rp, rf, rl]) => {
      const prods = rp.data || []
      const lotList = rl.data?.items || rl.data || []
      setProducts(prods)
      setFtas(rf.data || [])
      setLots(lotList)
      if (prods.length > 0) {
        const first = prods[0]
        setEvalReq(prev => ({ ...prev, productId: first.id, hsCode: first.hsCode || '9405.21.90' }))
        setSimReq(prev => ({ ...prev, productId: first.id }))
      }
      if (lotList.length > 0) {
        setSelectedLotId(String(lotList[0].id))
      }
    }).catch(e => setMsg({ ok: false, text: e.message }))
  }, [])

  useEffect(() => {
    if (!selectedLotId) return
    api.lot(Number(selectedLotId)).then(r => {
      const d = r.data
      setLotDetail(d)
      const outQty = Number(d?.quantity || 900)
      const fob = Math.max(100, Number(d?.fobUnitValue || 6.2) * outQty)
      const inQty = (d?.parents || []).length > 0 ? Math.round(outQty * 5.5) : Math.round(outQty * 1.12)
      const scrap = Math.max(0, Math.round((inQty - outQty) * 0.15))
      setMbInput({
        inputKg: inQty,
        outputKg: outQty,
        scrapKg: scrap,
        vomUsd: Math.round(fob * 0.62),
        vnmUsd: Math.round(fob * 0.38),
        fobUsd: Math.round(fob)
      })
    }).catch(() => {})
  }, [selectedLotId])

  const mbStats = useMemo(() => {
    const inp = Math.max(0.01, Number(mbInput.inputKg) || 0.01)
    const out = Math.max(0, Number(mbInput.outputKg) || 0)
    const scrap = Math.max(0, Number(mbInput.scrapKg) || 0)
    const diff = inp - (out + scrap)
    const variancePct = (Math.abs(diff) / inp) * 100
    const yieldPct = (out / inp) * 100
    const fob = Math.max(0.01, Number(mbInput.fobUsd) || 0.01)
    const vnm = Math.max(0, Number(mbInput.vnmUsd) || 0)
    const vom = Math.max(0, Number(mbInput.vomUsd) || 0)
    const rvcBuildDown = ((fob - vnm) / fob) * 100
    const rvcBuildUp = (vom / fob) * 100
    return {
      diff: Number(diff.toFixed(2)),
      variancePct: Number(variancePct.toFixed(1)),
      yieldPct: Number(yieldPct.toFixed(1)),
      rvcBuildDown: Number(rvcBuildDown.toFixed(1)),
      rvcBuildUp: Number(rvcBuildUp.toFixed(1)),
      balanced: variancePct <= 10,
      qualified: rvcBuildDown >= 40
    }
  }, [mbInput])

  const runEval = async (customReq) => {
    const r = customReq || evalReq
    try {
      const res = await api.evaluateRvc({
        productId: r.productId ? Number(r.productId) : null,
        hsCode: r.hsCode,
        fobTotal: Number(r.fobTotal || 0),
        vnmTotal: r.vnmTotal !== '' ? Number(r.vnmTotal) : null,
        vomTotal: r.vomTotal !== '' ? Number(r.vomTotal) : null,
        laborOverheadProfitUsd: Number(r.laborOverheadProfitUsd || 0),
        importCostShockPct: Number(r.importCostShockPct || 0),
        applyCumulation: !!r.applyCumulation
      })
      setEvalRes(res.data)
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const runSim = async (customReq) => {
    const r = customReq || simReq
    if (!r.productId) return
    try {
      const res = await api.simulateCumulation({
        productId: Number(r.productId),
        ftaCode: r.ftaCode,
        fobUnitOverride: r.fobUnitOverride ? Number(r.fobUnitOverride) : null,
        importCostShockPct: Number(r.importCostShockPct || 0),
        laborOverheadProfitUsd: Number(r.laborOverheadProfitUsd || 0),
        applyCumulation: !!r.applyCumulation
      })
      setSimRes(res.data)
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  useEffect(() => { if (evalReq.productId) runEval(evalReq) }, [evalReq.productId])
  useEffect(() => { if (simReq.productId) runSim(simReq) }, [simReq.productId, simReq.ftaCode, simReq.applyCumulation])

  const mbExportRows = useMemo(() => [
    ['Lô sản xuất (Mass Balance)', lotDetail?.code || 'Nhập thủ công', lotDetail?.productName || '—', 'Tham chiếu lô'],
    ['NVL Đầu vào (kg/đv)', fmtNum(mbInput.inputKg), 'Đầu vào', 'Kiểm toán đầu vào'],
    ['Thành phẩm Ra (kg/đv)', fmtNum(mbInput.outputKg), `Yield ${mbStats.yieldPct}%`, 'Định mức thu hồi'],
    ['Hao hụt / Phế phẩm', fmtNum(mbInput.scrapKg), `Lệch ${mbStats.diff} (${mbStats.variancePct}%)`, mbStats.balanced ? 'Đạt cân bằng' : 'Cần rà soát'],
    ['Giá trị VOM (Có xuất xứ)', fmtUsd(mbInput.vomUsd), `Build-Up ${mbStats.rvcBuildUp}%`, 'Nội địa / FTA'],
    ['Giá trị VNM (Không xuất xứ)', fmtUsd(mbInput.vnmUsd), 'Ngoài khối FTA', 'NVL nhập khẩu'],
    ['Tổng FOB lô ($)', fmtUsd(mbInput.fobUsd), `Build-Down ${mbStats.rvcBuildDown}%`, `Ngưỡng >=40%`],
    ['Kết luận Kỹ thuật (B3)', mbStats.qualified && mbStats.balanced ? 'ĐỦ ĐIỀU KIỆN NỘP C/O' : 'CẦN BỔ SUNG / TĂNG VOM', `Lô cha: ${(lotDetail?.parents || []).length}`, mbStats.qualified ? 'ĐẠT RVC' : 'CHƯA ĐẠT']
  ], [mbInput, mbStats, lotDetail])

  useVinaPageExport(
    tab === 'multi-fta'
      ? {
          title: 'Đánh giá Quy tắc Xuất xứ Đa FTA (RVC)',
          onExportExcel: evalRes
            ? () => api.exportTableExcel({
                title: `Đánh giá Quy tắc Xuất xứ Đa FTA — ${evalRes.productName}`,
                fileName: 'MiniOrigin-MultiFTA-RVC.xlsx',
                headers: ['FTA', 'Form', 'Ngưỡng %', 'FOB ($)', 'VOM ($)', 'VNM ($)', 'Build-Down %', 'Build-Up %', 'CTH', 'Tiêu chí đạt', 'Thuế FTA %', 'Tiết kiệm ($)', 'Kết quả'],
                rows: (evalRes.evaluations || []).map(x => [x.ftaCode, x.formName, x.thresholdPct, x.fobValue, x.vomValue, x.vnmValue, x.rvcBuildDownPct, x.rvcBuildUpPct, x.cthPassed ? 'Đạt' : 'Không', x.criterionMatched, x.ftaRatePct, x.dutySavedUsd, x.qualified ? 'ĐẠT' : 'KHÔNG ĐẠT'])
              })
            : null,
          onExportPdf: evalRes
            ? () => api.exportTablePdf({
                title: `PHÂN TÍCH RVC ĐA FTA — ${evalRes.productName}`,
                fileName: 'MiniOrigin-MultiFTA-RVC.pdf',
                headers: ['FTA', 'Form', 'Ngưỡng', 'Build-Down', 'Build-Up', 'CTH', 'Tiêu chí', 'Tiết kiệm ($)', 'Đạt'],
                rows: (evalRes.evaluations || []).map(x => [x.ftaCode, x.formName, `${x.thresholdPct}%`, `${x.rvcBuildDownPct}%`, `${x.rvcBuildUpPct}%`, x.cthPassed ? 'OK' : '—', x.criterionMatched, fmtUsd(x.dutySavedUsd), x.qualified ? 'ĐẠT' : 'KHÔNG'])
              })
            : null
        }
      : tab === 'cumulation'
        ? {
            title: 'Mô phỏng BOM & Cộng gộp Xuất xứ FTA',
            onExportExcel: simRes?.simulatedResult
              ? () => api.exportTableExcel({
                  title: `Mô phỏng Cộng gộp BOM (${simRes.ftaCode}) — ${simRes.productName || ''}`,
                  fileName: `MiniOrigin-BOM-Cumulation-${simRes.ftaCode}.xlsx`,
                  headers: ['Thành phần BOM', 'HS Code', 'Nước XX', 'SL', 'Chi phí ($)', 'Trạng thái gốc', `Sau Cộng gộp ${simRes.ftaCode}`, 'RVC sau cộng gộp %'],
                  rows: (simRes.components || []).length > 0
                    ? simRes.components.map(c => [c.componentName, c.componentHsCode || '—', c.originCountryCode, c.qtyPerUnit, c.effectiveLineCost, c.baseStatus, c.simulatedStatus, `${simRes.simulatedResult.rvcBuildDownPct}%`])
                    : [['(Chưa khai báo BOM)', '—', '—', 0, 0, `${simRes.baseResult?.rvcBuildDownPct ?? 0}%`, `${simRes.simulatedResult.rvcBuildDownPct}%`, `${simRes.simulatedResult.rvcBuildDownPct}%`]]
                })
              : null,
            onExportPdf: simRes?.simulatedResult
              ? () => api.exportTablePdf({
                  title: `MÔ PHỎNG CỘNG GỘP BOM (${simRes.ftaCode}) — RVC ${simRes.simulatedResult.rvcBuildDownPct}%`,
                  fileName: `MiniOrigin-BOM-Cumulation-${simRes.ftaCode}.pdf`,
                  headers: ['Thành phần BOM', 'HS', 'Nước XX', 'SL', 'Chi phí ($)', 'Trạng thái gốc', 'Sau Cộng gộp'],
                  rows: (simRes.components || []).length > 0
                    ? simRes.components.map(c => [c.componentName, c.componentHsCode || '—', c.originCountryCode, c.qtyPerUnit, fmtUsd(c.effectiveLineCost), c.baseStatus, c.simulatedStatus])
                    : [['Chưa có dòng BOM chi tiết', '—', simRes.ftaCode, 0, '$0.00', `${simRes.baseResult?.rvcBuildDownPct ?? 0}%`, `${simRes.simulatedResult.rvcBuildDownPct}%`]]
                })
              : null
          }
        : {
            title: 'Cân bằng Khối lượng & VOM/VNM (B3)',
            onExportExcel: () => api.exportTableExcel({
              title: 'Bảng Cân bằng Khối lượng & Chỉ số RVC VOM/VNM (B3)',
              fileName: 'MiniOrigin-Mass-Balance.xlsx',
              headers: ['Chỉ tiêu', 'Giá trị', 'Tỷ lệ / Diễn giải', 'Đánh giá'],
              rows: mbExportRows
            }),
            onExportPdf: () => api.exportTablePdf({
              title: 'BÁO CÁO CÂN BẰNG KHỐI LƯỢNG & RVC VOM/VNM',
              fileName: 'MiniOrigin-Mass-Balance.pdf',
              headers: ['Chỉ tiêu', 'Giá trị', 'Tỷ lệ / Diễn giải', 'Đánh giá'],
              rows: mbExportRows
            })
          },
    [tab, evalRes, simRes, mbExportRows]
  )

  const createDraftCo = async (ev) => {
    try {
      const prod = products.find(p => p.id === Number(evalReq.productId))
      const r = await api.createCo({
        formType: ev.formName,
        ftaCode: ev.ftaCode,
        productName: prod?.name || evalRes?.productName || 'Sản phẩm mô phỏng',
        hsCode: evalRes?.hsCode || evalReq.hsCode,
        destinationCountry: ev.ftaCode === 'ACFTA' ? 'CN' : ev.ftaCode === 'AKFTA' ? 'KR' : ev.ftaCode === 'EVFTA' ? 'DE' : 'SG',
        fobTotalValue: Number(ev.fobValue || 0),
        vnmTotalValue: Number(ev.vnmValue || 0),
        vomTotalValue: Number(ev.vomValue || 0),
        rvcThresholdPct: Number(ev.thresholdPct || 40),
        notes: `Khởi tạo từ RVC Simulator (${ev.criterionMatched}, RVC=${ev.rvcBuildDownPct}%).`
      })
      setMsg({ ok: true, text: `Đã lập hồ sơ ${ev.formName} (#${r.data.id}). Chuyển sang quy trình C/O để kiểm định.` })
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  return (
    <>
      <Flash msg={msg} />
      <div className="card">
        <div className="card-header">
          <div>
            <h1 className="card-title">Động cơ Tính Xuất xứ Đa FTA & Mô phỏng Cộng gộp BOM (Wave 2-3)</h1>
            <div className="muted">So sánh ATIGA (Form D), ACFTA (Form E), AKFTA (Form AK), EVFTA (EUR.1) · Build-Down / Build-Up / CTH / De Minimis</div>
          </div>
          <div className="row" style={{ gap: 8 }}>
            <button type="button" className="btn ghost sm" onClick={() => nav('/rvc-simulator?tab=mass-balance&view=reference')}>Bảng tham chiếu nhập tay</button>
            <button type="button" className="btn sm" onClick={() => nav('/co-certificates')}><Icon name="cert" size={14} /> Mở Hồ sơ C/O</button>
          </div>
        </div>

        <div className="muted" role="note" style={{ margin: '8px 0 12px' }}>
          Luồng mô phỏng FTA/C/O cũ: dữ liệu cấu hình, đánh giá điều kiện và bản xuất chưa được kiểm định theo nguồn pháp lý. Không dùng kết quả này làm xác nhận cấp C/O. Bảng tham chiếu nhập tay là chế độ riêng, không tự lấy dữ liệu.
        </div>
        <div className="tabs">
          <button type="button" className={`tab-btn ${tab === 'multi-fta' ? 'active' : ''}`} onClick={() => setTab('multi-fta')}>
            Đánh giá Đa FTA (ATIGA / ACFTA / AKFTA / EVFTA)
          </button>
          <button type="button" className={`tab-btn ${tab === 'cumulation' ? 'active' : ''}`} onClick={() => setTab('cumulation')}>
            Mô phỏng BOM & Cộng gộp Xuất xứ (Cumulation)
          </button>
          <button type="button" className={`tab-btn ${tab === 'mass-balance' ? 'active' : ''}`} onClick={() => setTab('mass-balance')}>
            Cân bằng Khối lượng & VOM/VNM (B3)
          </button>
        </div>

        {tab === 'multi-fta' ? (
          <>
            <div className="filter-bar">
              <div className="f-item">
                <label>Sản phẩm (đọc BOM tự động)</label>
                <select value={evalReq.productId} onChange={e => {
                  const p = products.find(x => x.id === Number(e.target.value))
                  setEvalReq({ ...evalReq, productId: e.target.value, hsCode: p?.hsCode || evalReq.hsCode })
                }}>
                  <option value="">— Nhập thông số thủ công —</option>
                  {products.map(p => <option key={p.id} value={p.id}>{p.code} — {p.name}</option>)}
                </select>
              </div>
              <div className="f-item" style={{ maxWidth: 160 }}>
                <label>HS Code</label>
                <input className="mono" value={evalReq.hsCode} onChange={e => setEvalReq({ ...evalReq, hsCode: e.target.value })} />
              </div>
              <div className="f-item" style={{ maxWidth: 160 }}>
                <label>Tổng FOB lô (USD)</label>
                <input type="number" value={evalReq.fobTotal} onChange={e => setEvalReq({ ...evalReq, fobTotal: e.target.value })} />
              </div>
              <div className="f-item" style={{ maxWidth: 155 }}>
                <label>Nhân công & Lợi nhuận ($)</label>
                <input type="number" value={evalReq.laborOverheadProfitUsd} onChange={e => setEvalReq({ ...evalReq, laborOverheadProfitUsd: e.target.value })} />
              </div>
              <div className="f-item" style={{ maxWidth: 145 }}>
                <label>Biến động giá VNM (%)</label>
                <input type="number" value={evalReq.importCostShockPct} onChange={e => setEvalReq({ ...evalReq, importCostShockPct: e.target.value })} />
              </div>
              <label style={{ display: 'flex', alignItems: 'center', gap: 6, marginBottom: 6 }}>
                <input type="checkbox" checked={evalReq.applyCumulation} onChange={e => setEvalReq({ ...evalReq, applyCumulation: e.target.checked })} />
                <span>Cộng gộp FTA</span>
              </label>
              <button type="button" className="btn sm" onClick={() => runEval()}>
                <Icon name="sliders" size={14} /> Tính Đa FTA
              </button>
            </div>

            {evalRes && (
              <>
                <div className="dl">
                  <div className="dl-item"><span className="k">Sản phẩm đánh giá</span><span className="v">{evalRes.productName}</span></div>
                  <div className="dl-item"><span className="k">HS Code / PSR</span><span className="v mono">{evalRes.hsCode} · {evalRes.psrRule}</span></div>
                  <div className="dl-item"><span className="k">Tổng FOB phân tích</span><span className="v tnum">{fmtUsd(evalRes.fobTotal)}</span></div>
                  <div className="dl-item"><span className="k">Số dòng BOM / Cộng gộp</span><span className="v">{evalRes.bomLinesCount} NVL · {evalRes.cumulationApplied ? 'Đang bật Cộng gộp' : 'Chỉ tính nội địa VN'}</span></div>
                </div>

                <div className="table-wrap">
                  <table>
                    <thead>
                      <tr>
                        <th>Hiệp định · Form</th>
                        <th className="right">Ngưỡng RVC</th>
                        <th className="right">Build-Down %</th>
                        <th className="right">Build-Up %</th>
                        <th className="right">VOM / VNM</th>
                        <th>CTH / De Minimis</th>
                        <th>Tiêu chí đạt</th>
                        <th className="right">MFN → FTA</th>
                        <th className="right">Tiết kiệm ($)</th>
                        <th>Kết quả</th>
                        <th className="right">Hồ sơ C/O</th>
                      </tr>
                    </thead>
                    <tbody>
                      {(evalRes.evaluations || []).map(ev => (
                        <tr key={ev.ftaCode}>
                          <td>
                            <div style={{ fontWeight: 700 }}>{ev.ftaCode} · <span className="badge primary">{ev.formName}</span></div>
                            <div className="muted" style={{ fontSize: 11 }}>{ev.ftaName}</div>
                          </td>
                          <td className="right tnum">&ge;{ev.thresholdPct}%</td>
                          <td className="right tnum" style={{ fontWeight: 700, color: ev.rvcBuildDownPct >= ev.thresholdPct ? 'var(--ok)' : 'var(--err)' }}>
                            {ev.rvcBuildDownPct}%
                          </td>
                          <td className="right tnum">{ev.rvcBuildUpPct}%</td>
                          <td className="right tnum">{fmtUsd(ev.vomValue)} / {fmtUsd(ev.vnmValue)}</td>
                          <td>
                            <div className="row" style={{ gap: 4 }}>
                              <Badge text={ev.cthPassed ? 'CTH Đạt' : 'Trùng HS4'} css={ev.cthPassed ? 'success' : 'warning'} />
                              <span className="pill tnum">DM {ev.deMinimisPct}%</span>
                            </div>
                          </td>
                          <td><span className="pill">{ev.criterionMatched}</span></td>
                          <td className="right tnum">{ev.mfnRatePct}% &rarr; <strong style={{ color: 'var(--ok)' }}>{ev.ftaRatePct}%</strong></td>
                          <td className="right tnum" style={{ fontWeight: 700, color: 'var(--ok)' }}>{fmtUsd(ev.dutySavedUsd)}</td>
                          <td><Badge text={ev.qualified ? 'ĐỦ ĐIỀU KIỆN' : 'CHƯA ĐẠT'} css={ev.qualified ? 'success' : 'danger'} /></td>
                          <td className="right">
                            <button type="button" className="btn ghost xs" onClick={() => createDraftCo(ev)}>Lập C/O</button>
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              </>
            )}
          </>
        ) : tab === 'cumulation' ? (
          <>
            <div className="filter-bar">
              <div className="f-item">
                <label>Sản phẩm cần mô phỏng BOM</label>
                <select value={simReq.productId} onChange={e => setSimReq({ ...simReq, productId: e.target.value })}>
                  <option value="">— Chọn sản phẩm —</option>
                  {products.map(p => <option key={p.id} value={p.id}>{p.code} — {p.name} ({fmtUsd(p.fobUnitPrice)})</option>)}
                </select>
              </div>
              <div className="f-item" style={{ maxWidth: 190 }}>
                <label>Hiệp định áp dụng cộng gộp</label>
                <select value={simReq.ftaCode} onChange={e => setSimReq({ ...simReq, ftaCode: e.target.value })}>
                  <option value="">— Chọn FTA —</option>
                  {ftas.map(f => <option key={f.code} value={f.code}>{f.code} — {f.coFormName}</option>)}
                </select>
              </div>
              <div className="f-item" style={{ maxWidth: 150 }}>
                <label>Shock giá VNM (%)</label>
                <input type="number" step="1" value={simReq.importCostShockPct} onChange={e => setSimReq({ ...simReq, importCostShockPct: e.target.value })} />
              </div>
              <div className="f-item" style={{ maxWidth: 150 }}>
                <label>Chi phí NC/đv ($)</label>
                <input type="number" step="0.5" value={simReq.laborOverheadProfitUsd} onChange={e => setSimReq({ ...simReq, laborOverheadProfitUsd: e.target.value })} />
              </div>
              <label style={{ display: 'flex', alignItems: 'center', gap: 6, marginBottom: 6 }}>
                <input type="checkbox" checked={simReq.applyCumulation} onChange={e => setSimReq({ ...simReq, applyCumulation: e.target.checked })} />
                <span>Bật Cộng gộp thành viên FTA</span>
              </label>
              <button type="button" className="btn sm" onClick={() => runSim()}>
                <Icon name="sliders" size={14} /> Chạy Mô phỏng
              </button>
            </div>

            {simRes && simRes.simulatedResult && (
              <>
                <div className="kpi-grid">
                  <div className="kpi">
                    <div className="kpi-top"><span className="kpi-label">RVC Gốc (Không cộng gộp)</span></div>
                    <div className="kpi-val">{simRes.baseResult.rvcBuildDownPct}%</div>
                    <div className="kpi-sub"><span>VOM {fmtUsd(simRes.baseResult.vom)} · VNM {fmtUsd(simRes.baseResult.vnm)}</span></div>
                  </div>
                  <div className="kpi">
                    <div className="kpi-top"><span className="kpi-label">RVC Sau Cộng gộp ({simRes.ftaCode})</span></div>
                    <div className="kpi-val" style={{ color: simRes.simulatedResult.qualified ? 'var(--ok)' : 'var(--err)' }}>
                      {simRes.simulatedResult.rvcBuildDownPct}%
                    </div>
                    <div className="kpi-sub">
                      <span>Tăng thêm: {simRes.simulatedResult.rvcGainPct >= 0 ? `+${simRes.simulatedResult.rvcGainPct}%` : `${simRes.simulatedResult.rvcGainPct}%`}</span>
                      <span className="delta-up">Biên {simRes.simulatedResult.marginBufferPct >= 0 ? `+${simRes.simulatedResult.marginBufferPct}%` : `${simRes.simulatedResult.marginBufferPct}%`}</span>
                    </div>
                  </div>
                  <div className="kpi">
                    <div className="kpi-top"><span className="kpi-label">RVC Build-Up (+NC)</span></div>
                    <div className="kpi-val">{simRes.simulatedResult.rvcBuildUpPct}%</div>
                    <div className="kpi-sub"><span>Ngưỡng {simRes.formName}: &ge;{simRes.thresholdPct}%</span></div>
                  </div>
                  <div className="kpi">
                    <div className="kpi-top"><span className="kpi-label">Tiết kiệm thuế / 1 đv</span></div>
                    <div className="kpi-val" style={{ color: 'var(--ok)' }}>{fmtUsd(simRes.simulatedResult.dutySavedPerUnitUsd)}</div>
                    <div className="kpi-sub"><span>MFN {simRes.simulatedResult.mfnRatePct}% &rarr; FTA {simRes.simulatedResult.ftaRatePct}%</span></div>
                  </div>
                </div>

                <div className="muted" style={{ marginBottom: 10 }}>
                  Khối thành viên cộng gộp ({simRes.ftaCode}): <span className="mono">{simRes.memberCountries}</span>
                </div>

                <div className="table-wrap">
                  <table>
                    <thead>
                      <tr>
                        <th>Thành phần BOM</th>
                        <th>HS Thành phần</th>
                        <th>Nước XX</th>
                        <th className="right">SL</th>
                        <th className="right">Chi phí ($)</th>
                        <th>Trạng thái gốc</th>
                        <th>Sau Cộng gộp {simRes.ftaCode}</th>
                      </tr>
                    </thead>
                    <tbody>
                      {(simRes.components || []).map(c => (
                        <tr key={c.id}>
                          <td><strong>{c.componentName}</strong></td>
                          <td className="mono">{c.componentHsCode || '—'}</td>
                          <td><span className="pill mono">{c.originCountryCode}</span></td>
                          <td className="right tnum">{c.qtyPerUnit}</td>
                          <td className="right tnum">{fmtUsd(c.effectiveLineCost)}</td>
                          <td><Badge text={c.baseStatus} css={c.baseStatus.includes('VOM') ? 'success' : 'warning'} /></td>
                          <td>
                            <Badge text={c.simulatedStatus} css={c.simulatedStatus.includes('VOM') ? 'success' : 'danger'} />
                            {c.flippedByCumulation && <span className="badge info" style={{ marginLeft: 6 }}>Đổi VNM → VOM</span>}
                          </td>
                        </tr>
                      ))}
                      {(simRes.components || []).length === 0 && (
                        <tr><td colSpan={7} className="muted" style={{ padding: 20 }}>Sản phẩm này chưa khai báo cấu phần BOM. Hãy vào Danh mục Sản phẩm & BOM để thêm NVL.</td></tr>
                      )}
                    </tbody>
                  </table>
                </div>
              </>
            )}
          </>
        ) : (
          <>
            <div className="filter-bar">
              <div className="f-item" style={{ minWidth: 230 }}>
                <label>Chọn Lô sản xuất thực tế (Mass Balance)</label>
                <select value={selectedLotId} onChange={e => setSelectedLotId(e.target.value)}>
                  <option value="">— Chọn lô sản xuất —</option>
                  {lots.map(l => <option key={l.id} value={l.id}>{l.code} — {l.productName}</option>)}
                </select>
              </div>
              <div className="f-item" style={{ maxWidth: 145 }}>
                <label>NVL Đầu vào (kg/đv)</label>
                <input type="number" value={mbInput.inputKg} onChange={e => setMbInput({ ...mbInput, inputKg: e.target.value })} />
              </div>
              <div className="f-item" style={{ maxWidth: 145 }}>
                <label>Thành phẩm Ra (kg/đv)</label>
                <input type="number" value={mbInput.outputKg} onChange={e => setMbInput({ ...mbInput, outputKg: e.target.value })} />
              </div>
              <div className="f-item" style={{ maxWidth: 135 }}>
                <label>Hao hụt / Phế phẩm</label>
                <input type="number" value={mbInput.scrapKg} onChange={e => setMbInput({ ...mbInput, scrapKg: e.target.value })} />
              </div>
              <div className="f-item" style={{ maxWidth: 145 }}>
                <label>Giá trị VOM ($)</label>
                <input type="number" value={mbInput.vomUsd} onChange={e => setMbInput({ ...mbInput, vomUsd: e.target.value })} />
              </div>
              <div className="f-item" style={{ maxWidth: 145 }}>
                <label>Giá trị VNM ($)</label>
                <input type="number" value={mbInput.vnmUsd} onChange={e => setMbInput({ ...mbInput, vnmUsd: e.target.value })} />
              </div>
              <div className="f-item" style={{ maxWidth: 145 }}>
                <label>Tổng FOB lô ($)</label>
                <input type="number" value={mbInput.fobUsd} onChange={e => setMbInput({ ...mbInput, fobUsd: e.target.value })} />
              </div>
            </div>

            <div className="kpi-grid">
              <div className="kpi">
                <div className="kpi-top"><span className="kpi-label">Hiệu suất Thu hồi (Yield)</span></div>
                <div className="kpi-val">{mbStats.yieldPct}%</div>
                <div className="kpi-sub"><span>Vào {fmtNum(mbInput.inputKg)} → Ra {fmtNum(mbInput.outputKg)}</span></div>
              </div>
              <div className="kpi">
                <div className="kpi-top"><span className="kpi-label">Chênh lệch Cân bằng KL</span></div>
                <div className="kpi-val" style={{ color: mbStats.balanced ? 'var(--ok)' : 'var(--warn)' }}>{mbStats.diff} ({mbStats.variancePct}%)</div>
                <div className="kpi-sub"><span>{mbStats.balanced ? 'Đạt chuẩn kiểm toán C/O' : 'Cần rà soát định mức hao hụt'}</span></div>
              </div>
              <div className="kpi">
                <div className="kpi-top"><span className="kpi-label">RVC Build-Down (Ngưỡng &ge;40%)</span></div>
                <div className="kpi-val" style={{ color: mbStats.qualified ? 'var(--ok)' : 'var(--err)' }}>{mbStats.rvcBuildDown}%</div>
                <div className="kpi-sub"><span>Build-Up (VOM/FOB): {mbStats.rvcBuildUp}%</span></div>
              </div>
              <div className="kpi">
                <div className="kpi-top"><span className="kpi-label">Kết luận Kỹ thuật (B3)</span></div>
                <div className="kpi-val" style={{ fontSize: 16 }}>
                  <Badge text={mbStats.qualified && mbStats.balanced ? 'ĐỦ ĐIỀU KIỆN NỘP C/O' : 'CẦN BỔ SUNG / TĂNG VOM'} css={mbStats.qualified && mbStats.balanced ? 'success' : 'warning'} />
                </div>
                <div className="kpi-sub"><span>Lô: {lotDetail?.code || '—'} · {(lotDetail?.parents || []).length} lô cha</span></div>
              </div>
            </div>

            <div className="row" style={{ gap: 8, marginTop: 8 }}>
              <button type="button" className="btn sm" onClick={() => {
                setEvalReq(prev => ({ ...prev, fobTotal: mbInput.fobUsd, vnmTotal: mbInput.vnmUsd, vomTotal: mbInput.vomUsd }))
                setTab('multi-fta')
                runEval({ ...evalReq, fobTotal: mbInput.fobUsd, vnmTotal: mbInput.vnmUsd, vomTotal: mbInput.vomUsd })
              }}>
                <Icon name="sliders" size={14} /> Đưa số liệu này sang Đánh giá Đa FTA
              </button>
              <button type="button" className="btn ghost sm" onClick={() => nav('/co-certificates')}>
                <Icon name="cert" size={14} /> Sang B4 · Duyệt 4 mắt & Nộp C/O
              </button>
            </div>
          </>
        )}
      </div>
    </>
  )
}
