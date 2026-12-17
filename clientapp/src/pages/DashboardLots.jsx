import React, { useEffect, useState } from 'react'
import { useNavigate, useSearchParams } from 'react-router-dom'
import { api, fmtDate, fmtUsd, fmtNum, GLNTYPES, LOTSTATUSES } from '../api'
import { Icon, Badge, Flash, Pager } from '../components/Ui'
import { VinaWorkflowMap, useVinaPageExport } from '../vinacore-ui/index.js'

export function Dashboard() {
  const nav = useNavigate()
  const [d, setD] = useState(null)
  const [bi, setBi] = useState(null)
  const [lots, setLots] = useState([])
  const [glns, setGlns] = useState([])
  const [meta, setMeta] = useState({ ftas: 6, hsCodes: 0, products: 0, pendingCo: 0, coDebt: 0, overdueDebt: 0 })

  const load = async () => {
    const [rd, rl, rg, rbi, rf, rh, rp, rco, rcus] = await Promise.all([
      api.dashboard(),
      api.lots(),
      api.glns(),
      api.originBi(),
      api.ftas().catch(() => ({ data: [] })),
      api.hsCodes().catch(() => ({ data: [] })),
      api.products().catch(() => ({ data: [] })),
      api.cos().catch(() => ({ data: [] })),
      api.customs().catch(() => ({ data: [] }))
    ])
    setD(rd.data); setLots(rl.data); setGlns(rg.data); setBi(rbi.data)
    const ftaList = rf.data?.items || rf.data || []
    const hsList = rh.data?.items || rh.data || []
    const prodList = rp.data?.items || rp.data || []
    const coList = rco.data?.items || rco.data || []
    const cusList = rcus.data?.items || rcus.data || []
    setMeta({
      ftas: rf.data?.totalCount ?? ftaList.length,
      hsCodes: rh.data?.totalCount ?? hsList.length,
      products: rp.data?.totalCount ?? prodList.length,
      pendingCo: coList.filter(c => c.status < 4).length,
      coDebt: cusList.filter(x => x.coDebtStatus !== 'Cleared').length,
      overdueDebt: cusList.filter(x => x.coDebtStatus === 'Overdue').length
    })
  }
  useEffect(() => {
    load()
    const onRefresh = () => load()
    window.addEventListener('miniorigin-refresh', onRefresh)
    return () => window.removeEventListener('miniorigin-refresh', onRefresh)
  }, [])

  useVinaPageExport({
    title: 'Tổng quan Luồng C/O FTA & Truy xuất Nguồn gốc',
    onExportExcel: () => api.exportOriginExcel(),
    onExportPdf: () => api.exportOriginPdf()
  }, [])

  if (!d) return <div className="card muted">Đang tải dữ liệu tổng quan…</div>

  const statusGroups = LOTSTATUSES.map((lbl, idx) => ({
    label: lbl,
    count: lots.filter(l => l.status === idx).length,
    color: idx === 0 ? '#065f46' : idx === 1 ? '#0284c7' : idx === 2 ? '#10b981' : '#dc2626'
  }))
  const maxSt = Math.max(1, ...statusGroups.map(s => s.count))

  const epcisStages = bi?.epcisStageCounts || []
  const maxEp = Math.max(1, ...epcisStages.map(x => x.count))

  const glnGroups = GLNTYPES.slice(0, 5).map((lbl, idx) => ({
    label: lbl,
    count: glns.filter(g => g.typeCode === idx).length
  }))

  const recalledCount = lots.filter(l => l.status === 3).length
  const workflowSteps = [
    {
      id: 'b1', stepNo: 1, phase: 'input',
      title: 'Hiệp định 6 FTA, Mã HS & Quy tắc PSR',
      subtitle: 'Cấu hình 6 FTA, biểu thuế MFN/FTA, hạn ngạch TRQ & quy tắc PSR',
      role: 'Xuất nhập khẩu',
      count: `${meta.ftas} FTA · ${meta.hsCodes} HS`,
      status: 'ok',
      to: '/masters/ftas?tab=ftas'
    },
    {
      id: 'b2', stepNo: 2, phase: 'input',
      title: 'Định mức BOM & Nguyên liệu VOM/VNM',
      subtitle: 'Khai báo GTIN-14, cấu phần NVL nội địa VOM & nhập khẩu VNM',
      role: 'Sản xuất',
      count: meta.products,
      countLabel: 'BOM SP',
      status: 'ok',
      to: '/products'
    },
    {
      id: 'b3', stepNo: 3, phase: 'process',
      title: 'Cân bằng Khối lượng & Tính RVC >=40%',
      subtitle: 'Cân bằng khối lượng vào/ra, cộng gộp FTA & mô phỏng Build-Down/Up',
      role: 'Kỹ thuật',
      count: `${bi?.summary?.avgRvcPct ?? 0}%`,
      countLabel: 'RVC TB',
      status: (bi?.summary?.avgRvcPct ?? 0) >= 40 ? 'ok' : 'warn',
      to: '/rvc-simulator?tab=mass-balance',
      passLabel: 'Bước 4 · Nộp C/O ECOSYS',
      passRoute: '/co-certificates',
      failLabel: 'Điều chỉnh Định mức BOM',
      failRoute: '/products'
    },
    {
      id: 'b4', stepNo: 4, phase: 'approve',
      title: 'Kiểm duyệt 4 mắt & Nộp C/O (ECOSYS)',
      subtitle: 'Xác minh HS Code, duyệt 4 mắt, cấp Form E/D & xuất XML ECOSYS',
      role: 'Kiểm soát',
      count: meta.pendingCo,
      countLabel: 'hồ sơ chờ',
      pendingCount: meta.pendingCo,
      status: meta.pendingCo > 0 ? 'warn' : 'ok',
      to: '/co-certificates',
      passLabel: 'Bước 5 · Quản lý Lô VNACCS',
      passRoute: '/customs',
      failLabel: 'Kiểm tra Hồ sơ RVC',
      failRoute: '/co-rvc'
    },
    {
      id: 'b5', stepNo: 5, phase: 'process',
      title: 'Quản lý Lô & Nợ C/O 30 ngày VNACCS',
      subtitle: 'Theo dõi phân luồng Xanh/Vàng/Đỏ, thanh khoản nợ C/O 30 ngày',
      role: 'Hải quan',
      count: meta.coDebt,
      countLabel: 'nợ C/O',
      pendingCount: meta.coDebt,
      status: meta.overdueDebt > 0 ? 'danger' : meta.coDebt > 0 ? 'warn' : 'ok',
      to: '/customs',
      passLabel: 'Bước 7 · Tiết kiệm Thuế',
      passRoute: '/reports',
      failLabel: 'Bước 6 · Khóa Lô Recall',
      failRoute: '/trace'
    },
    {
      id: 'b6', stepNo: 6, phase: 'finance',
      title: 'Truy hồi Xuôi/Ngược & Khóa Lô Recall',
      subtitle: 'Truy vết phả hệ EPCIS SHA-256, cảnh báo lô cha & khóa thu hồi',
      role: 'QA/QC',
      count: recalledCount > 0 ? `${recalledCount} thu hồi` : `${d.events} EPCIS`,
      status: recalledCount > 0 ? 'danger' : 'ok',
      to: '/trace'
    },
    {
      id: 'b7', stepNo: 7, phase: 'done',
      title: 'Tiết kiệm Thuế FTA & Độ nhạy RVC',
      subtitle: 'Phân tích thuế NK tiết kiệm, độ nhạy RVC khi giá VNM biến động',
      role: 'Quản lý',
      count: fmtUsd(bi?.summary?.totalDutySaved ?? 0),
      status: 'ok',
      to: '/reports'
    }
  ]

  return (
    <>
      <VinaWorkflowMap
        title="Bản đồ Luồng C/O FTA & Truy xuất Nguồn gốc (7 Bước)"
        subtitle="Lọc theo vai trò phụ trách hoặc nhấp 1 chạm để đi thẳng tới màn hình/tab nghiệp vụ thực tế."
        steps={workflowSteps}
        activeStepId="b1"
        onSelectStep={(step) => (step?.route || step?.to) && nav(step.route || step.to)}
      />

      <div className="kpi-grid">
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Tổng lô sản xuất</span><div className="kpi-icon"><Icon name="box" size={17} /></div></div>
          <div className="kpi-val">{d.lots}</div>
          <div className="kpi-sub"><span>Độ phủ EPCIS E2E: {bi?.summary?.e2eCompletenessPct ?? 0}%</span><span className="delta-up">GS1 Lot</span></div>
        </div>
        <div className="kpi" style={{ cursor: 'pointer' }} onClick={() => nav('/co-certificates')}>
          <div className="kpi-top"><span className="kpi-label">Chứng nhận C/O Form E/D</span><div className="kpi-icon"><Icon name="cert" size={17} /></div></div>
          <div className="kpi-val">{bi?.summary?.issuedCo ?? 0} / {bi?.summary?.totalCo ?? 0}</div>
          <div className="kpi-sub"><span>Tiết kiệm thuế NK: {fmtUsd(bi?.summary?.totalDutySaved)}</span><span className="delta-up">RVC {bi?.summary?.avgRvcPct ?? 0}%</span></div>
        </div>
        <div className="kpi" style={{ cursor: 'pointer' }} onClick={() => nav('/epcis')}>
          <div className="kpi-top"><span className="kpi-label">Sự kiện EPCIS (Hash Chain)</span><div className="kpi-icon"><Icon name="activity" size={17} /></div></div>
          <div className="kpi-val">{d.events}</div>
          <div className="kpi-sub"><span>{d.ctes} chuẩn CTE trọng yếu</span><span className="delta-up">SHA-256</span></div>
        </div>
        <div className="kpi" style={{ cursor: 'pointer' }} onClick={() => nav('/glns')}>
          <div className="kpi-top"><span className="kpi-label">Địa điểm GS1 (GLN)</span><div className="kpi-icon"><Icon name="pin" size={17} /></div></div>
          <div className="kpi-val">{d.glns}</div>
          <div className="kpi-sub"><span>{glnGroups.reduce((s, g) => s + g.count, 0)} nội địa · Cửa khẩu · Cảng</span></div>
        </div>
      </div>

      <div className="charts-grid">
        <div className="card">
          <div className="card-header">
            <h2 className="card-title">Chuỗi sự kiện EPCIS CTE (5 giai đoạn)</h2>
            <button type="button" className="btn ghost xs" onClick={() => nav('/epcis')}>Mở Timeline EPCIS</button>
          </div>
          <svg viewBox="0 0 460 175" style={{ width: '100%', height: 175 }} role="img" aria-label="Biểu đồ EPCIS 5 giai đoạn">
            {epcisStages.map((s, i) => {
              const y = 10 + i * 33
              const w = Math.max(10, (s.count / maxEp) * 230)
              return (
                <g key={s.stage}>
                  <text x="4" y={y + 16} fontSize="12" fill="#334155" fontWeight="600">{s.stage}</text>
                  <rect x="122" y={y + 3} width="230" height="17" rx="6" fill="#ecfdf5" />
                  <rect x="122" y={y + 3} width={w} height="17" rx="6" fill="#065f46" />
                  <text x="364" y={y + 16} fontSize="12" fill="#0f172a" fontWeight="700" className="tnum">{s.count} sk ({s.lotsCovered} lô)</text>
                </g>
              )
            })}
          </svg>
        </div>

        <div className="card">
          <div className="card-header">
            <h2 className="card-title">Phân bổ trạng thái lô sản xuất</h2>
            <span className="pill">{lots.length} lô</span>
          </div>
          <svg viewBox="0 0 380 155" style={{ width: '100%', height: 155 }} role="img" aria-label="Biểu đồ trạng thái lô">
            {statusGroups.map((s, i) => {
              const y = 12 + i * 34
              const w = Math.max(8, (s.count / maxSt) * 190)
              return (
                <g key={s.label}>
                  <text x="4" y={y + 16} fontSize="12" fill="#475569" fontWeight="600">{s.label}</text>
                  <rect x="102" y={y + 3} width="190" height="17" rx="6" fill="#f1f5f9" />
                  <rect x="102" y={y + 3} width={w} height="17" rx="6" fill={s.color} />
                  <text x="304" y={y + 16} fontSize="12.5" fill="#0f172a" fontWeight="700" className="tnum">{s.count} lô</text>
                </g>
              )
            })}
          </svg>
        </div>
      </div>

      <div className="card">
        <div className="card-header">
          <h2 className="card-title">Lô sản xuất gần đây</h2>
          <div className="row">
            <span className="muted">Nhấp vào một dòng để mở chi tiết & chuỗi EPCIS</span>
            <button type="button" className="btn ghost xs" onClick={() => nav('/lots')}>Xem tất cả</button>
          </div>
        </div>
        <div className="table-wrap" data-no-row-detail="true">
          <table data-no-row-detail="true">
            <thead>
              <tr><th>Mã lô</th><th>Sản phẩm</th><th>HS Code</th><th>Xuất xứ GLN</th><th className="right">Số lượng</th><th className="right">FOB</th><th className="right">Sự kiện</th><th>Trạng thái</th><th></th></tr>
            </thead>
            <tbody>
              {lots.slice(0, 8).map(l => (
                <tr
                  key={l.id}
                  className="clickable"
                  onClick={() => nav(`/lots/${encodeURIComponent(l.code)}`)}
                  onDoubleClick={() => nav(`/lots/${encodeURIComponent(l.code)}`)}
                >
                  <td className="mono" style={{ fontWeight: 600, color: 'var(--brand)' }}>{l.code}</td>
                  <td>{l.productName}</td>
                  <td className="mono muted">{l.hsCode || '—'}</td>
                  <td className="muted cell-ellipsis" style={{ maxWidth: 190 }}>{l.origin || '—'}</td>
                  <td className="right tnum">{fmtNum(l.quantity)} {l.unit}</td>
                  <td className="right tnum">{l.fobUnitValue ? fmtUsd(l.fobUnitValue) : '—'}</td>
                  <td className="right tnum">{l.events}</td>
                  <td><Badge text={l.statusText} css={l.statusCss} /></td>
                  <td className="right"><span className="row-arrow">›</span></td>
                </tr>
              ))}
              {lots.length === 0 && <tr><td colSpan={9} className="muted" style={{ padding: 20 }}>Chưa có lô sản xuất.</td></tr>}
            </tbody>
          </table>
        </div>
      </div>
    </>
  )
}

export function Lots() {
  const nav = useNavigate()
  const [searchParams] = useSearchParams()
  const [data, setData] = useState({ items: [], totalCount: 0, page: 1, pageSize: 15, totalPages: 1 })
  const [q, setQ] = useState('')
  const [status, setStatus] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [msg, setMsg] = useState(null)

  const load = async (p = page, ps = pageSize) => {
    const r = await api.lots({ q, status, page: p, pageSize: ps })
    setData(r.data)
  }
  useEffect(() => { load(page, pageSize) }, [page, pageSize, status])
  useEffect(() => {
    if (searchParams.get('new') === '1') {
      nav('/lots/new', { replace: true })
    }
  }, [searchParams, nav])

  const rows = data.items || []

  useVinaPageExport({
    title: 'Quản lý Lô sản xuất & Phả hệ GS1',
    onExportExcel: () => api.exportTableExcel({
      title: 'Danh sách Lô sản xuất GS1',
      fileName: 'MiniOrigin-Lots.xlsx',
      headers: ['Mã lô', 'Sản phẩm', 'HS Code', 'Xuất xứ (GLN)', 'Số lượng', 'ĐVT', 'FOB/ĐV', 'Sự kiện', 'Trạng thái'],
      rows: rows.map(l => [l.code, l.productName, l.hsCode || '', l.origin || '—', l.quantity, l.unit || '', l.fobUnitValue, l.events, l.statusText])
    }),
    onExportPdf: () => api.exportTablePdf({
      title: 'DANH SÁCH LÔ SẢN XUẤT TRUY XUẤT GS1',
      fileName: 'MiniOrigin-Lots.pdf',
      headers: ['Mã lô', 'Sản phẩm', 'HS Code', 'Xuất xứ (GLN)', 'Số lượng', 'Sự kiện', 'Trạng thái'],
      rows: rows.map(l => [l.code, l.productName, l.hsCode || '—', l.origin || '—', `${l.quantity} ${l.unit || ''}`, l.events, l.statusText])
    })
  }, [rows])

  const removeLot = async (e, id, code) => {
    e.stopPropagation()
    if (!confirm(`Xóa lô sản xuất ${code}?`)) return
    try {
      const r = await api.deleteLot(id)
      setMsg({ ok: true, text: r.data.msg })
      load()
    } catch (err) { setMsg({ ok: false, text: err.message }) }
  }

  return (
    <>
      <Flash msg={msg} />
      <div className="card">
        <div className="card-header">
          <h1 className="card-title">Quản lý Lô sản xuất &amp; Phả hệ GS1</h1>
          <div className="row" style={{ gap: 8 }}>
            <button type="button" className="btn sm" onClick={() => nav('/lots/new')}><Icon name="plus" size={14} /> Tạo lô mới</button>
          </div>
        </div>
        <div className="filter-bar">
          <div className="f-item" style={{ maxWidth: 320 }}>
            <label>Tìm theo mã lô hoặc tên sản phẩm</label>
            <input placeholder="VD: GAO-ST25, Đèn LED…" value={q} onChange={e => setQ(e.target.value)} onKeyDown={e => e.key === 'Enter' && (setPage(1), load(1, pageSize))} />
          </div>
          <div className="f-item" style={{ maxWidth: 190 }}>
            <label>Trạng thái lô</label>
            <select value={status} onChange={e => { setStatus(e.target.value); setPage(1) }}>
              <option value="">— Tất cả —</option>
              {LOTSTATUSES.map((s, i) => <option key={i} value={i}>{s}</option>)}
            </select>
          </div>
          <button type="button" className="btn ghost sm" onClick={() => { setPage(1); load(1, pageSize) }}><Icon name="search" size={14} /> Lọc dữ liệu</button>
        </div>
        <div className="table-wrap" data-no-row-detail="true">
          <table data-no-row-detail="true">
            <thead>
              <tr><th>Mã lô</th><th>Sản phẩm</th><th>HS Code</th><th>Xuất xứ (GLN)</th><th className="right">Số lượng</th><th className="right">Sự kiện</th><th>Trạng thái</th><th>Ngày tạo</th><th className="right">Thao tác</th></tr>
            </thead>
            <tbody>
              {rows.map(l => (
                <tr
                  key={l.id}
                  className="clickable"
                  onClick={() => nav(`/lots/${encodeURIComponent(l.code)}`)}
                  onDoubleClick={() => nav(`/lots/${encodeURIComponent(l.code)}`)}
                  title="Nhấp để mở không gian chi tiết lô toàn trang"
                >
                  <td className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{l.code}</td>
                  <td>{l.productName}</td>
                  <td className="mono muted">{l.hsCode || '—'}</td>
                  <td className="muted cell-ellipsis" style={{ maxWidth: 185 }}>{l.origin || '—'}</td>
                  <td className="right tnum">{fmtNum(l.quantity)} {l.unit}</td>
                  <td className="right tnum">{l.events}</td>
                  <td><Badge text={l.statusText} css={l.statusCss} /></td>
                  <td className="muted tnum">{fmtDate(l.createdAt)}</td>
                  <td className="right" onClick={e => e.stopPropagation()}>
                    <div className="row" style={{ justifyContent: 'flex-end', gap: 5 }}>
                      <button type="button" className="btn ghost xs" onClick={() => nav(`/lots/${encodeURIComponent(l.code)}`)}>Chi tiết</button>
                      <button type="button" className="btn gray xs" title="Xóa" onClick={e => removeLot(e, l.id, l.code)}><Icon name="trash" size={12} /></button>
                    </div>
                  </td>
                </tr>
              ))}
              {rows.length === 0 && <tr><td colSpan={9} className="muted" style={{ padding: 22 }}>Chưa có lô phù hợp bộ lọc.</td></tr>}
            </tbody>
          </table>
        </div>
        <Pager page={data.page} pageSize={pageSize} totalCount={data.totalCount} totalPages={data.totalPages}
          onPage={setPage} onPageSize={(ps) => { setPageSize(ps); setPage(1) }} />
      </div>
    </>
  )
}
