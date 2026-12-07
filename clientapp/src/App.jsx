import React, { useEffect, useMemo, useState } from 'react'
import { Routes, Route, NavLink, Outlet, useLocation, useNavigate, useSearchParams } from 'react-router-dom'
import { api, fmtDate, fmtDateTime, GLNTYPES, LOTSTATUSES, parseKde } from './api'

/* ── Crisp SVG Icons ──────────────────────────────────────────────────────── */
const Icon = ({ name, size = 16 }) => {
  const p = { width: size, height: size, viewBox: '0 0 24 24', fill: 'none', stroke: 'currentColor', strokeWidth: 2, strokeLinecap: 'round', strokeLinejoin: 'round', 'aria-hidden': true }
  switch (name) {
    case 'brand': return <svg {...p}><path d="M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z" /><path d="M9 12l2 2 4-4" /></svg>
    case 'dash': return <svg {...p}><rect x="3" y="3" width="7" height="9" rx="1" /><rect x="14" y="3" width="7" height="5" rx="1" /><rect x="14" y="12" width="7" height="9" rx="1" /><rect x="3" y="16" width="7" height="5" rx="1" /></svg>
    case 'box': return <svg {...p}><path d="M21 16V8a2 2 0 0 0-1-1.73l-7-4a2 2 0 0 0-2 0l-7 4A2 2 0 0 0 3 8v8a2 2 0 0 0 1 1.73l7 4a2 2 0 0 0 2 0l7-4A2 2 0 0 0 21 16z" /><polyline points="3.27 6.96 12 12.01 20.73 6.96" /><line x1="12" y1="22.08" x2="12" y2="12" /></svg>
    case 'search': return <svg {...p}><circle cx="11" cy="11" r="8" /><line x1="21" y1="21" x2="16.65" y2="16.65" /></svg>
    case 'list': return <svg {...p}><line x1="8" y1="6" x2="21" y2="6" /><line x1="8" y1="12" x2="21" y2="12" /><line x1="8" y1="18" x2="21" y2="18" /><line x1="3" y1="6" x2="3.01" y2="6" /><line x1="3" y1="12" x2="3.01" y2="12" /><line x1="3" y1="18" x2="3.01" y2="18" /></svg>
    case 'pin': return <svg {...p}><path d="M21 10c0 7-9 13-9 13s-9-6-9-13a9 9 0 0 1 18 0z" /><circle cx="12" cy="10" r="3" /></svg>
    case 'tag': return <svg {...p}><path d="M20.59 13.41l-7.17 7.17a2 2 0 0 1-2.83 0L2 12V2h10l8.59 8.59a2 2 0 0 1 0 2.82z" /><line x1="7" y1="7" x2="7.01" y2="7" /></svg>
    case 'activity': return <svg {...p}><polyline points="22 12 18 12 15 21 9 3 6 12 2 12" /></svg>
    case 'menu': return <svg {...p}><line x1="3" y1="12" x2="21" y2="12" /><line x1="3" y1="6" x2="21" y2="6" /><line x1="3" y1="18" x2="21" y2="18" /></svg>
    case 'ext': return <svg {...p}><path d="M18 13v6a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V8a2 2 0 0 1 2-2h6" /><polyline points="15 3 21 3 21 9" /><line x1="10" y1="14" x2="21" y2="3" /></svg>
    case 'plus': return <svg {...p}><line x1="12" y1="5" x2="12" y2="19" /><line x1="5" y1="12" x2="19" y2="12" /></svg>
    case 'close': return <svg {...p}><line x1="18" y1="6" x2="6" y2="18" /><line x1="6" y1="6" x2="18" y2="18" /></svg>
    case 'qr': return <svg {...p}><rect x="3" y="3" width="7" height="7" /><rect x="14" y="3" width="7" height="7" /><rect x="3" y="14" width="7" height="7" /><path d="M14 14h3v3h-3zM18 18h3v3h-3zM14 20h2M20 14v2" /></svg>
    case 'file': return <svg {...p}><path d="M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z" /><polyline points="14 2 14 8 20 8" /></svg>
    case 'printer': return <svg {...p}><polyline points="6 9 6 2 18 2 18 9" /><path d="M6 18H4a2 2 0 0 1-2-2v-5a2 2 0 0 1 2-2h16a2 2 0 0 1 2 2v5a2 2 0 0 1-2 2h-2" /><rect x="6" y="14" width="12" height="8" /></svg>
    default: return <svg {...p}><circle cx="12" cy="12" r="9" /></svg>
  }
}

/* Deterministic scannable-style SVG QR matrix preview for Lot Code */
function LotQrSvg({ value, size = 112 }) {
  const cells = 15
  const seedStr = String(value || 'LOT')
  let h = 2166136261
  for (let i = 0; i < seedStr.length; i++) { h ^= seedStr.charCodeAt(i); h = Math.imul(h, 16777619) }
  const rects = []
  const isFinder = (r, c) => (r < 5 && c < 5) || (r < 5 && c >= cells - 5) || (r >= cells - 5 && c < 5)
  for (let r = 0; r < cells; r++) {
    for (let c = 0; c < cells; c++) {
      let on = false
      if (isFinder(r, c)) {
        const lr = r < 5 ? r : r - (cells - 5)
        const lc = c < 5 ? c : c - (cells - 5)
        on = lr === 0 || lr === 4 || lc === 0 || lc === 4 || (lr === 2 && lc === 2)
      } else {
        const v = (h ^ (r * 31 + c * 17)) >>> 0
        on = (v % 5) < 2
      }
      if (on) rects.push(<rect key={`${r}-${c}`} x={c + 1} y={r + 1} width={1} height={1} fill="#065f46" rx="0.15" />)
    }
  }
  return (
    <svg width={size} height={size} viewBox={`0 0 ${cells + 2} ${cells + 2}`} style={{ background: '#fff', border: '1px solid var(--brand-border)', borderRadius: 10 }}>
      {rects}
    </svg>
  )
}

function Badge({ text, css }) { return <span className={`badge ${css || 'secondary'}`}>{text}</span> }
function Flash({ msg }) { return msg ? <div className={`flash ${msg.ok ? 'ok' : 'err'}`}>{msg.text}</div> : null }
function Field({ label, children }) { return <div style={{ flex: 1, minWidth: 0 }}><label>{label}</label>{children}</div> }

function Modal({ title, onClose, wide, children, footer }) {
  useEffect(() => {
    const h = (e) => { if (e.key === 'Escape') onClose() }
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [onClose])
  return (
    <div className="modal-bg" onClick={onClose}>
      <div className={`modal ${wide ? 'wide' : ''}`} onClick={e => e.stopPropagation()}>
        <div className="modal-head">
          <h2>{title}</h2>
          <button className="btn gray xs" onClick={onClose} aria-label="Đóng"><Icon name="close" size={14} /></button>
        </div>
        <div className="modal-body">{children}</div>
        {footer && <div className="modal-foot">{footer}</div>}
      </div>
    </div>
  )
}

function Drawer({ title, subtitle, badge, onClose, children, footer }) {
  useEffect(() => {
    const h = (e) => { if (e.key === 'Escape') onClose() }
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [onClose])
  return (
    <div className="drawer-bg" onClick={onClose}>
      <aside className="drawer-panel" role="dialog" aria-modal="true" onClick={e => e.stopPropagation()}>
        <div className="drawer-head">
          <div>
            <div className="row" style={{ gap: 8 }}>
              <h2 className="drawer-title">{title}</h2>
              {badge}
            </div>
            {subtitle && <div className="drawer-sub">{subtitle}</div>}
          </div>
          <button className="btn gray xs" onClick={onClose} aria-label="Đóng chi tiết"><Icon name="close" size={14} /></button>
        </div>
        <div className="drawer-body">{children}</div>
        {footer && <div className="drawer-foot">{footer}</div>}
      </aside>
    </div>
  )
}

/* ── Navigation Structure (2-level VinaCore Enterprise Layout) ─────────────── */
const MODULES = [
  {
    key: 'overview', label: 'Tổng quan', icon: 'dash', path: '/',
    match: (p) => p === '/',
    subs: [{ to: '/', label: 'Bảng điều khiển', icon: 'dash', end: true }]
  },
  {
    key: 'trace', label: 'Truy xuất nguồn gốc', icon: 'box', path: '/lots',
    match: (p) => p.startsWith('/lots') || p.startsWith('/trace'),
    subs: [
      { to: '/lots', label: 'Lô sản xuất', icon: 'box' },
      { to: '/trace', label: 'Tra cứu & QR công khai', icon: 'search' }
    ]
  },
  {
    key: 'catalog', label: 'Danh mục GS1', icon: 'list', path: '/ctes',
    match: (p) => p.startsWith('/ctes') || p.startsWith('/glns') || p.startsWith('/products'),
    subs: [
      { to: '/ctes', label: 'Sự kiện (CTE & KDE)', icon: 'list' },
      { to: '/glns', label: 'Địa điểm (GLN)', icon: 'pin' },
      { to: '/products', label: 'Danh mục sản phẩm', icon: 'tag' }
    ]
  }
]

function Layout() {
  const loc = useLocation()
  const nav = useNavigate()
  const [collapsed, setCollapsed] = useState(false)
  const [subFilter, setSubFilter] = useState('')
  const [cmdOpen, setCmdOpen] = useState(false)
  const [cmdQ, setCmdQ] = useState('')

  const activeMod = useMemo(() => MODULES.find(m => m.match(loc.pathname)) || MODULES[0], [loc.pathname])
  const activeSub = useMemo(() => activeMod.subs.find(s => s.to === loc.pathname) || activeMod.subs[0], [activeMod, loc.pathname])

  useEffect(() => {
    const h = (e) => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') {
        e.preventDefault()
        setCmdOpen(o => !o)
        setCmdQ('')
      } else if (e.key === 'Escape') {
        setCmdOpen(false)
      }
    }
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [])

  const cmdItems = useMemo(() => {
    const all = [
      { label: 'Bảng điều khiển tổng quan', cat: 'Tổng quan', to: '/' },
      { label: 'Quản lý Lô sản xuất', cat: 'Truy xuất', to: '/lots' },
      { label: 'Tạo lô sản xuất mới', cat: 'Thao tác', to: '/lots?new=1' },
      { label: 'Tra cứu nguồn gốc & QR công khai', cat: 'Truy xuất', to: '/trace' },
      { label: 'Tra cứu nhanh: GAO-ST25-2026-A', cat: 'Truy xuất', to: '/trace?code=GAO-ST25-2026-A' },
      { label: 'Loại sự kiện chuẩn (CTE & KDE)', cat: 'Danh mục GS1', to: '/ctes' },
      { label: 'Địa điểm chuẩn GS1 (GLN)', cat: 'Danh mục GS1', to: '/glns' },
      { label: 'Danh mục sản phẩm truy xuất', cat: 'Danh mục GS1', to: '/products' }
    ]
    const q = cmdQ.trim().toLowerCase()
    return q ? all.filter(x => x.label.toLowerCase().includes(q) || x.cat.toLowerCase().includes(q)) : all
  }, [cmdQ])

  const filteredSubs = activeMod.subs.filter(s => !subFilter || s.label.toLowerCase().includes(subFilter.toLowerCase()))

  return (
    <div className="vc-shell">
      <header className="vc-topbar">
        <div className="vc-brand" onClick={() => nav('/')}>
          <div className="vc-brand-mark"><Icon name="brand" size={18} /></div>
          <div>
            <div className="vc-brand-name">MiniOrigin</div>
            <div className="vc-brand-sub">Truy xuất nguồn gốc GS1</div>
          </div>
        </div>

        <nav className="vc-top-tabs" aria-label="Phân hệ chính">
          {MODULES.map(m => (
            <button key={m.key} type="button"
              className={`vc-top-tab ${activeMod.key === m.key ? 'active' : ''}`}
              onClick={() => nav(m.path)}>
              <Icon name={m.icon} size={15} />
              <span>{m.label}</span>
            </button>
          ))}
        </nav>

        <div className="vc-top-right">
          <button type="button" className="vc-top-btn" onClick={() => { setCmdOpen(true); setCmdQ('') }}>
            <Icon name="search" size={14} />
            <span>Tìm nhanh</span>
            <span className="vc-kbd">Ctrl+K</span>
          </button>
          <a className="vc-top-btn" href="https://minisso.onrender.com/portal" target="_blank" rel="noopener noreferrer">
            <span>Portal</span>
            <Icon name="ext" size={13} />
          </a>
        </div>
      </header>

      <div className="vc-body">
        <aside className={`vc-sidebar ${collapsed ? 'collapsed' : ''}`}>
          <div className="vc-sidebar-head">
            <span className="vc-sidebar-title">{activeMod.label}</span>
            <button type="button" className="vc-collapse-btn" onClick={() => setCollapsed(c => !c)} aria-label="Thu gọn menu">
              <Icon name="menu" size={15} />
            </button>
          </div>
          <div className="vc-sidebar-search">
            <input placeholder="Lọc chức năng..." value={subFilter} onChange={e => setSubFilter(e.target.value)} />
          </div>
          <nav className="vc-subnav" aria-label="Menu phân hệ">
            {filteredSubs.map(s => (
              <NavLink key={s.to} to={s.to} end={s.end} className={({ isActive }) => `vc-sublink ${isActive ? 'active' : ''}`}>
                <Icon name={s.icon} size={16} />
                <span>{s.label}</span>
              </NavLink>
            ))}
          </nav>
          <div className="vc-sidebar-foot">
            <span>VinaCore GS1 Suite</span>
            <span className="badge primary">v2.0</span>
          </div>
        </aside>

        <main className="vc-main">
          <div className="vc-subbar">
            <div className="breadcrumb">
              <span>{activeMod.label}</span>
              <span>/</span>
              <strong>{activeSub?.label}</strong>
            </div>
            <div className="row" style={{ gap: 8 }}>
              <button type="button" className="btn ghost sm" onClick={() => api.exportOriginExcel().catch(e => alert(e.message))}>
                <Icon name="file" size={14} /> Xuất Excel (.xlsx)
              </button>
              <button type="button" className="btn ghost sm" onClick={() => api.exportOriginPdf().catch(e => alert(e.message))}>
                <Icon name="printer" size={14} /> In / Tải PDF
              </button>
              <button type="button" className="btn ghost sm" onClick={() => nav('/trace')}>
                <Icon name="qr" size={14} /> Tra cứu mã lô
              </button>
              <button type="button" className="btn sm" onClick={() => nav('/lots?new=1')}>
                <Icon name="plus" size={14} /> Tạo lô mới
              </button>
            </div>
          </div>
          <div className="content-body">
            <Outlet />
          </div>
        </main>
      </div>

      {cmdOpen && (
        <div className="modal-bg" onClick={() => setCmdOpen(false)}>
          <div className="modal cmd-modal" onClick={e => e.stopPropagation()}>
            <input autoFocus className="cmd-input" placeholder="Nhập tên màn hình, thao tác hoặc mã lô..." value={cmdQ} onChange={e => setCmdQ(e.target.value)} />
            <div className="cmd-list">
              {cmdItems.map((it, i) => (
                <button key={i} type="button" className="cmd-item" onClick={() => { setCmdOpen(false); nav(it.to) }}>
                  <span>{it.label}</span>
                  <span className="pill">{it.cat}</span>
                </button>
              ))}
              {cmdItems.length === 0 && <div className="muted" style={{ padding: 14 }}>Không có kết quả phù hợp.</div>}
            </div>
          </div>
        </div>
      )}
    </div>
  )
}

/* ── 1. Executive Dashboard ────────────────────────────────────────────────── */
function Dashboard() {
  const [d, setD] = useState(null)
  const [lots, setLots] = useState([])
  const [glns, setGlns] = useState([])
  const [openLotId, setOpenLotId] = useState(null)

  const load = async () => {
    const [rd, rl, rg] = await Promise.all([api.dashboard(), api.lots(), api.glns()])
    setD(rd.data); setLots(rl.data); setGlns(rg.data)
  }
  useEffect(() => { load() }, [])

  if (!d) return <div className="card muted">Đang tải dữ liệu tổng quan…</div>

  const statusGroups = LOTSTATUSES.map((lbl, idx) => ({
    label: lbl,
    count: lots.filter(l => l.status === idx).length,
    color: idx === 0 ? '#065f46' : idx === 1 ? '#0284c7' : idx === 2 ? '#10b981' : '#dc2626'
  }))
  const maxSt = Math.max(1, ...statusGroups.map(s => s.count))

  const glnGroups = GLNTYPES.map((lbl, idx) => ({
    label: lbl,
    count: glns.filter(g => g.typeCode === idx).length
  }))
  const maxGln = Math.max(1, ...glnGroups.map(g => g.count))

  return (
    <>
      <div className="kpi-grid">
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Tổng lô sản xuất</span><div className="kpi-icon"><Icon name="box" size={17} /></div></div>
          <div className="kpi-val">{d.lots}</div>
          <div className="kpi-sub"><span>Đang theo dõi toàn chuỗi</span><span className="delta-up">GS1 Lot</span></div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Sự kiện ghi nhận</span><div className="kpi-icon"><Icon name="activity" size={17} /></div></div>
          <div className="kpi-val">{d.events}</div>
          <div className="kpi-sub"><span>Dữ liệu CTE & KDE xác thực</span><span className="delta-up">Realtime</span></div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Chuẩn sự kiện (CTE)</span><div className="kpi-icon"><Icon name="list" size={17} /></div></div>
          <div className="kpi-val">{d.ctes}</div>
          <div className="kpi-sub"><span>Điểm kiểm soát trọng yếu</span></div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Địa điểm GS1 (GLN)</span><div className="kpi-icon"><Icon name="pin" size={17} /></div></div>
          <div className="kpi-val">{d.glns}</div>
          <div className="kpi-sub"><span>Trang trại · Nhà máy · Kho</span></div>
        </div>
      </div>

      <div className="charts-grid">
        <div className="card">
          <div className="card-header">
            <h2 className="card-title">Phân bổ trạng thái lô sản xuất</h2>
            <span className="muted">Nhấn vào bảng bên dưới để xem chi tiết</span>
          </div>
          <svg viewBox="0 0 460 155" style={{ width: '100%', height: 165 }} role="img" aria-label="Biểu đồ trạng thái lô">
            {statusGroups.map((s, i) => {
              const y = 14 + i * 34
              const w = Math.max(8, (s.count / maxSt) * 260)
              return (
                <g key={s.label}>
                  <text x="4" y={y + 16} fontSize="12" fill="#475569" fontWeight="600">{s.label}</text>
                  <rect x="115" y={y + 3} width="260" height="18" rx="6" fill="#f1f5f9" />
                  <rect x="115" y={y + 3} width={w} height="18" rx="6" fill={s.color} />
                  <text x="388" y={y + 16} fontSize="12.5" fill="#0f172a" fontWeight="700" className="tnum">{s.count} lô</text>
                </g>
              )
            })}
          </svg>
        </div>

        <div className="card">
          <div className="card-header">
            <h2 className="card-title">Mạng lưới địa điểm (GLN)</h2>
            <span className="pill">{glns.length} điểm</span>
          </div>
          <svg viewBox="0 0 360 155" style={{ width: '100%', height: 165 }} role="img" aria-label="Biểu đồ địa điểm GLN">
            {glnGroups.map((g, i) => {
              const y = 10 + i * 28
              const w = Math.max(6, (g.count / maxGln) * 180)
              return (
                <g key={g.label}>
                  <text x="4" y={y + 14} fontSize="11.5" fill="#475569" fontWeight="600">{g.label}</text>
                  <rect x="98" y={y + 3} width="180" height="14" rx="5" fill="#ecfdf5" />
                  <rect x="98" y={y + 3} width={w} height="14" rx="5" fill="#10b981" />
                  <text x="290" y={y + 14} fontSize="12" fill="#065f46" fontWeight="700">{g.count}</text>
                </g>
              )
            })}
          </svg>
        </div>
      </div>

      <div className="card">
        <div className="card-header">
          <h2 className="card-title">Lô sản xuất gần đây</h2>
          <span className="muted">Nhấp vào một dòng để mở ngăn chi tiết & ghi sự kiện</span>
        </div>
        <div className="table-wrap">
          <table>
            <thead>
              <tr><th>Mã lô</th><th>Sản phẩm</th><th>Xuất xứ GLN</th><th className="right">Số lượng</th><th className="right">Sự kiện</th><th>Trạng thái</th><th></th></tr>
            </thead>
            <tbody>
              {lots.slice(0, 8).map(l => (
                <tr key={l.id} className="clickable" onClick={() => setOpenLotId(l.id)}>
                  <td className="mono" style={{ fontWeight: 600 }}>{l.code}</td>
                  <td>{l.productName}</td>
                  <td className="muted">{l.origin || '—'}</td>
                  <td className="right tnum">{l.quantity} {l.unit}</td>
                  <td className="right tnum">{l.events}</td>
                  <td><Badge text={l.statusText} css={l.statusCss} /></td>
                  <td className="right"><span className="row-arrow">›</span></td>
                </tr>
              ))}
              {lots.length === 0 && <tr><td colSpan={7} className="muted" style={{ padding: 20 }}>Chưa có lô sản xuất.</td></tr>}
            </tbody>
          </table>
        </div>
      </div>

      {openLotId && <LotDetailDrawer id={openLotId} onClose={() => setOpenLotId(null)} onChanged={load} />}
    </>
  )
}

/* ── 2. Lots & Lot Detail Drawer ───────────────────────────────────────────── */
function Lots() {
  const [searchParams, setSearchParams] = useSearchParams()
  const [rows, setRows] = useState([])
  const [q, setQ] = useState('')
  const [open, setOpen] = useState(null)
  const [showCreate, setShowCreate] = useState(false)

  const load = () => api.lots(q).then(r => setRows(r.data))
  useEffect(() => { load() }, [])
  useEffect(() => {
    if (searchParams.get('new') === '1') {
      setShowCreate(true)
      setSearchParams({}, { replace: true })
    }
  }, [searchParams, setSearchParams])

  return (
    <>
      <div className="card">
        <div className="card-header">
          <h1 className="card-title">Danh sách lô sản xuất</h1>
          <div className="row" style={{ gap: 8 }}>
            <button type="button" className="btn ghost sm" onClick={() => api.exportTableExcel({
              title: 'Danh sach Lo san xuat',
              fileName: 'MiniOrigin-Lots.xlsx',
              headers: ['Mã lô', 'Sản phẩm', 'Xuất xứ (GLN)', 'Số lượng', 'ĐVT', 'Sự kiện', 'Trạng thái'],
              rows: rows.map(l => [l.code, l.productName, l.origin || '—', l.quantity, l.unit || '', l.events, l.statusText])
            }).catch(e => alert(e.message))}>
              <Icon name="file" size={14} /> Xuất Excel (.xlsx)
            </button>
            <button type="button" className="btn ghost sm" onClick={() => api.exportTablePdf({
              title: 'DANH SÁCH LÔ SẢN XUẤT TRUY XUẤT GS1',
              fileName: 'MiniOrigin-Lots.pdf',
              headers: ['Mã lô', 'Sản phẩm', 'Xuất xứ (GLN)', 'Số lượng', 'Sự kiện', 'Trạng thái'],
              rows: rows.map(l => [l.code, l.productName, l.origin || '—', `${l.quantity} ${l.unit || ''}`, l.events, l.statusText])
            }).catch(e => alert(e.message))}>
              <Icon name="printer" size={14} /> In / Tải PDF
            </button>
            <button type="button" className="btn sm" onClick={() => setShowCreate(true)}><Icon name="plus" size={14} /> Tạo lô mới</button>
          </div>
        </div>
        <div className="filter-bar">
          <div className="f-item" style={{ maxWidth: 320 }}>
            <label>Tìm theo mã lô hoặc tên sản phẩm</label>
            <input placeholder="VD: GAO-ST25, Cà phê…" value={q} onChange={e => setQ(e.target.value)} onKeyDown={e => e.key === 'Enter' && load()} />
          </div>
          <button type="button" className="btn ghost sm" onClick={load}><Icon name="search" size={14} /> Lọc dữ liệu</button>
        </div>
        <div className="table-wrap">
          <table>
            <thead>
              <tr><th>Mã lô</th><th>Sản phẩm</th><th>Xuất xứ (GLN)</th><th className="right">Số lượng</th><th className="right">Sự kiện</th><th>Trạng thái</th><th>Ngày tạo</th><th></th></tr>
            </thead>
            <tbody>
              {rows.map(l => (
                <tr key={l.id} className="clickable" onClick={() => setOpen(l.id)}>
                  <td className="mono" style={{ fontWeight: 600 }}>{l.code}</td>
                  <td>{l.productName}</td>
                  <td className="muted">{l.origin || '—'}</td>
                  <td className="right tnum">{l.quantity} {l.unit}</td>
                  <td className="right tnum">{l.events}</td>
                  <td><Badge text={l.statusText} css={l.statusCss} /></td>
                  <td className="muted tnum">{fmtDate(l.createdAt)}</td>
                  <td className="right"><span className="row-arrow">›</span></td>
                </tr>
              ))}
              {rows.length === 0 && <tr><td colSpan={8} className="muted" style={{ padding: 22 }}>Chưa có lô phù hợp bộ lọc.</td></tr>}
            </tbody>
          </table>
        </div>
      </div>

      {open && <LotDetailDrawer id={open} onClose={() => setOpen(null)} onChanged={load} />}
      {showCreate && <LotFormModal onClose={() => setShowCreate(false)} onSaved={() => { setShowCreate(false); load() }} />}
    </>
  )
}

function LotDetailDrawer({ id, onClose, onChanged }) {
  const nav = useNavigate()
  const [l, setL] = useState(null)
  const [ctes, setCtes] = useState([])
  const [glns, setGlns] = useState([])
  const [msg, setMsg] = useState(null)
  const [ev, setEv] = useState({ cteId: '', glnId: '', operator: '', kde: {} })
  const [parent, setParent] = useState('')

  const load = () => api.lot(id).then(r => setL(r.data))
  useEffect(() => {
    load()
    api.ctes().then(r => setCtes(r.data))
    api.glns().then(r => setGlns(r.data))
  }, [id])

  const flash = (ok, text) => { setMsg({ ok, text }); setTimeout(() => setMsg(null), 3500) }

  if (!l) return <Drawer title="Đang tải chi tiết lô…" onClose={onClose}><p className="muted">Đang tải…</p></Drawer>

  const cte = ctes.find(c => c.id === Number(ev.cteId))
  const addEvent = async () => {
    try {
      const r = await api.addEvent(id, { cteId: Number(ev.cteId), glnId: ev.glnId ? Number(ev.glnId) : null, operator: ev.operator, kde: ev.kde })
      flash(true, r.data.msg)
      setEv({ cteId: '', glnId: '', operator: '', kde: {} })
      await load()
      onChanged()
    } catch (e) { flash(false, e.message) }
  }

  const linkParent = async () => {
    try {
      const r = await api.link(id, { parentCode: parent })
      flash(true, r.data.msg)
      setParent('')
      await load()
      onChanged()
    } catch (e) { flash(false, e.message) }
  }

  const setStatus = async (status) => {
    try {
      const r = await api.setLotStatus(id, status)
      flash(true, r.data.msg)
      await load()
      onChanged()
    } catch (e) { flash(false, e.message) }
  }

  const statusSteps = [
    { idx: 0, label: 'Đang mở' },
    { idx: 1, label: 'Đã xuất' },
    { idx: 2, label: 'Đã bán' }
  ]

  return (
    <Drawer
      title={`Lô ${l.code}`}
      subtitle={l.productName}
      badge={<Badge text={l.statusText} css={l.status === 0 ? 'primary' : l.status === 1 ? 'info' : l.status === 2 ? 'success' : 'danger'} />}
      onClose={onClose}
      footer={
        <>
          <div className="row" style={{ gap: 6 }}>
            {l.status !== 1 && l.status !== 3 && <button type="button" className="btn ghost sm" onClick={() => setStatus(1)}>Xuất kho</button>}
            {l.status !== 2 && l.status !== 3 && <button type="button" className="btn success sm" onClick={() => setStatus(2)}>Hoàn tất bán</button>}
            {l.status !== 3 && <button type="button" className="btn danger sm" onClick={() => setStatus(3)}>Thu hồi lô</button>}
          </div>
          <div className="row" style={{ gap: 6 }}>
            <button type="button" className="btn ghost sm" onClick={() => api.exportLotCertificatePdf(l.id).catch(e => flash(false, e.message))}>
              <Icon name="printer" size={14} /> In / Tải PDF Chứng nhận
            </button>
            <button type="button" className="btn sm" onClick={() => { onClose(); nav(`/trace?code=${encodeURIComponent(l.code)}`) }}>
              <Icon name="qr" size={14} /> Xem phả hệ công khai
            </button>
          </div>
        </>
      }
    >
      <Flash msg={msg} />

      {l.status !== 3 && (
        <div className="stepper">
          {statusSteps.map((s, i) => (
            <div key={s.idx} className={`step-node ${l.status > s.idx ? 'done' : l.status === s.idx ? 'active' : ''}`}>
              <div className="step-dot">{l.status > s.idx ? '✓' : i + 1}</div>
              <span className="step-label">{s.label}</span>
              {i < statusSteps.length - 1 && <div className="step-line" />}
            </div>
          ))}
        </div>
      )}

      <div className="row" style={{ alignItems: 'flex-start', gap: 16, marginBottom: 14 }}>
        <div style={{ flex: 1 }}>
          <div className="dl" style={{ marginBottom: 0 }}>
            <div className="dl-item"><span className="k">Mã lô GS1</span><span className="v mono">{l.code}</span></div>
            <div className="dl-item"><span className="k">Sản phẩm</span><span className="v">{l.productName}</span></div>
            <div className="dl-item"><span className="k">Xuất xứ GLN</span><span className="v">{l.origin || '—'}</span></div>
            <div className="dl-item"><span className="k">Số lượng</span><span className="v tnum">{l.quantity} {l.unit}</span></div>
          </div>
        </div>
        <div style={{ textAlign: 'center', flexShrink: 0 }}>
          <LotQrSvg value={l.code} size={108} />
          <div className="muted" style={{ fontSize: 11, marginTop: 4 }}>QR Truy xuất</div>
        </div>
      </div>

      {l.parents.length > 0 && (
        <>
          <div className="section-h">Nguyên liệu đầu vào (Lô cha)</div>
          <div className="row" style={{ gap: 6, marginBottom: 10 }}>
            {l.parents.map(p => <span key={p.id} className="badge primary mono">{p.code} · {p.productName}</span>)}
          </div>
        </>
      )}

      <div className="section-h">Hành trình sự kiện ({l.events.length})</div>
      <div className="timeline">
        {l.events.map((e, i) => (
          <div key={i} className="tl-item">
            <div className="tl-dot" />
            <div className="row" style={{ justifyContent: 'space-between' }}>
              <strong>{e.cteName}</strong>
              <span className="muted tnum" style={{ fontSize: 11.5 }}>{fmtDateTime(e.eventTime)}</span>
            </div>
            <div className="muted" style={{ fontSize: 12 }}>{e.gln || 'Chưa gắn GLN'}{e.operator ? ` · ${e.operator}` : ''}</div>
            {parseKde(e.kde).length > 0 && (
              <div className="row" style={{ gap: 5, marginTop: 4 }}>
                {parseKde(e.kde).map(([k, v]) => <span key={k} className="pill">{k}: {v}</span>)}
              </div>
            )}
          </div>
        ))}
        {l.events.length === 0 && <div className="muted">Chưa có sự kiện nào được ghi cho lô này.</div>}
      </div>

      <div className="card" style={{ background: 'var(--surface-subtle)', marginTop: 16 }}>
        <div className="section-h" style={{ marginTop: 0 }}>Ghi nhận sự kiện CTE mới</div>
        <div className="form-grid">
          <Field label="Loại sự kiện (CTE) *">
            <select value={ev.cteId} onChange={e => setEv({ ...ev, cteId: e.target.value, kde: {} })}>
              <option value="">— Chọn sự kiện —</option>
              {ctes.map(c => <option key={c.id} value={c.id}>{c.name}</option>)}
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
        <div style={{ marginTop: 12 }}>
          <button type="button" className="btn sm" onClick={addEvent} disabled={!ev.cteId}><Icon name="plus" size={14} /> Ghi sự kiện</button>
        </div>
      </div>

      <div className="card" style={{ background: '#fffbeb', borderColor: '#fde68a', marginBottom: 0 }}>
        <div className="row" style={{ alignItems: 'flex-end' }}>
          <Field label="Liên kết lô nguyên liệu đầu vào (mã lô cha)">
            <input placeholder="VD: LUA-DT-2026-001" value={parent} onChange={e => setParent(e.target.value)} />
          </Field>
          <button type="button" className="btn warning sm" onClick={linkParent} disabled={!parent.trim()}>Liên kết phả hệ</button>
        </div>
      </div>
    </Drawer>
  )
}

function LotFormModal({ onClose, onSaved }) {
  const [glns, setGlns] = useState([])
  const [f, setF] = useState({ code: '', productName: '', unit: 'kg', quantity: 100, originGlnId: '' })
  const [err, setErr] = useState('')
  useEffect(() => { api.glns().then(r => setGlns(r.data)) }, [])
  const up = (k, v) => setF({ ...f, [k]: v })
  const save = async () => {
    try {
      if (!f.productName.trim()) { setErr('Vui lòng nhập tên sản phẩm.'); return }
      await api.createLot({ ...f, quantity: Number(f.quantity), originGlnId: f.originGlnId ? Number(f.originGlnId) : null })
      onSaved()
    } catch (e) { setErr(e.message) }
  }
  return (
    <Modal title="Tạo lô sản xuất mới" onClose={onClose} footer={
      <><button type="button" className="btn gray sm" onClick={onClose}>Hủy</button><button type="button" className="btn sm" onClick={save}>Lưu lô sản xuất</button></>
    }>
      {err && <Flash msg={{ ok: false, text: err }} />}
      <div className="form-grid">
        <Field label="Mã lô (để trống = tự sinh)">
          <input placeholder="VD: GAO-2026-009" value={f.code} onChange={e => up('code', e.target.value)} />
        </Field>
        <Field label="Tên sản phẩm *">
          <input placeholder="VD: Gạo hữu cơ ST25" value={f.productName} onChange={e => up('productName', e.target.value)} />
        </Field>
        <Field label="Số lượng">
          <input type="number" min="0" value={f.quantity} onChange={e => up('quantity', e.target.value)} />
        </Field>
        <Field label="Đơn vị tính">
          <input value={f.unit} onChange={e => up('unit', e.target.value)} />
        </Field>
        <Field label="Địa điểm xuất xứ (GLN)">
          <select value={f.originGlnId} onChange={e => up('originGlnId', e.target.value)}>
            <option value="">— Chọn địa điểm —</option>
            {glns.map(g => <option key={g.id} value={g.id}>{g.name}</option>)}
          </select>
        </Field>
      </div>
    </Modal>
  )
}

/* ── 3. CTE & KDE Catalog with Slide-Over Detail Drawer ────────────────────── */
function Ctes() {
  const [rows, setRows] = useState([])
  const [selected, setSelected] = useState(null)
  const [nf, setNf] = useState({ name: '', code: '' })
  const [msg, setMsg] = useState(null)

  const load = async () => {
    const r = await api.ctes()
    setRows(r.data)
    if (selected) {
      const updated = r.data.find(x => x.id === selected.id)
      if (updated) setSelected(updated)
    }
  }
  useEffect(() => { load() }, [])

  const add = async () => {
    try {
      if (!nf.name.trim()) return
      await api.createCte({ ...nf, ordinal: rows.length + 1 })
      setNf({ name: '', code: '' })
      setMsg({ ok: true, text: 'Đã tạo loại sự kiện CTE mới.' })
      load()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  return (
    <>
      <Flash msg={msg} />
      <div className="card">
        <div className="card-header"><h1 className="card-title">Thêm loại sự kiện trọng yếu (CTE)</h1></div>
        <div className="row" style={{ alignItems: 'flex-end' }}>
          <Field label="Mã CTE"><input placeholder="VD: INSPECT" value={nf.code} onChange={e => setNf({ ...nf, code: e.target.value })} /></Field>
          <Field label="Tên sự kiện *"><input placeholder="VD: Kiểm định chất lượng" value={nf.name} onChange={e => setNf({ ...nf, name: e.target.value })} /></Field>
          <button type="button" className="btn sm" onClick={add}><Icon name="plus" size={14} /> Thêm CTE</button>
        </div>
      </div>

      <div className="card">
        <div className="card-header">
          <h2 className="card-title">Danh sách chuẩn CTE & trường KDE</h2>
          <span className="muted">Nhấp vào một dòng để cấu hình trường KDE</span>
        </div>
        <div className="table-wrap">
          <table>
            <thead><tr><th>Mã CTE</th><th>Tên sự kiện</th><th className="right">Số trường KDE</th><th>Trường tiêu biểu</th><th></th></tr></thead>
            <tbody>
              {rows.map(c => (
                <tr key={c.id} className="clickable" onClick={() => setSelected(c)}>
                  <td className="mono" style={{ fontWeight: 600 }}>{c.code}</td>
                  <td><strong>{c.name}</strong></td>
                  <td className="right tnum">{c.kdes.length}</td>
                  <td>{c.kdes.slice(0, 3).map(k => <span key={k.id} className="pill" style={{ marginRight: 4 }}>{k.label}</span>)}</td>
                  <td className="right"><span className="row-arrow">›</span></td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </div>

      {selected && <CteDetailDrawer cte={selected} onClose={() => setSelected(null)} onChanged={load} />}
    </>
  )
}

function CteDetailDrawer({ cte, onClose, onChanged }) {
  const [f, setF] = useState({ key: '', label: '', unit: '', required: false })
  const [msg, setMsg] = useState(null)
  const save = async () => {
    try {
      if (!f.key.trim() || !f.label.trim()) { setMsg({ ok: false, text: 'Cần Key và Nhãn hiển thị.' }); return }
      await api.addKde(cte.id, { ...f, ordinal: cte.kdes.length + 1 })
      setF({ key: '', label: '', unit: '', required: false })
      setMsg({ ok: true, text: 'Đã thêm trường KDE.' })
      onChanged()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }
  return (
    <Drawer title={cte.name} subtitle={`Mã chuẩn CTE: ${cte.code}`} badge={<span className="badge primary">{cte.kdes.length} KDE</span>} onClose={onClose}>
      <Flash msg={msg} />
      <div className="section-h" style={{ marginTop: 0 }}>Danh sách trường dữ liệu (KDE)</div>
      <div className="table-wrap" style={{ marginBottom: 18 }}>
        <table>
          <thead><tr><th>Nhãn</th><th>Key</th><th>Đơn vị</th><th>Bắt buộc</th></tr></thead>
          <tbody>
            {cte.kdes.map(k => (
              <tr key={k.id}>
                <td><strong>{k.label}</strong></td>
                <td className="mono">{k.key}</td>
                <td className="muted">{k.unit || '—'}</td>
                <td>{k.required ? <Badge text="Bắt buộc" css="warning" /> : <span className="muted">Tùy chọn</span>}</td>
              </tr>
            ))}
            {cte.kdes.length === 0 && <tr><td colSpan={4} className="muted">Chưa có trường dữ liệu KDE.</td></tr>}
          </tbody>
        </table>
      </div>

      <div className="card" style={{ background: 'var(--surface-subtle)', marginBottom: 0 }}>
        <div className="section-h" style={{ marginTop: 0 }}>Thêm trường dữ liệu KDE mới</div>
        <div className="form-grid">
          <Field label="Key *"><input placeholder="VD: humidity" value={f.key} onChange={e => setF({ ...f, key: e.target.value })} /></Field>
          <Field label="Nhãn *"><input placeholder="VD: Độ ẩm" value={f.label} onChange={e => setF({ ...f, label: e.target.value })} /></Field>
          <Field label="Đơn vị"><input placeholder="VD: %" value={f.unit} onChange={e => setF({ ...f, unit: e.target.value })} /></Field>
        </div>
        <label style={{ display: 'flex', alignItems: 'center', gap: 8, marginTop: 10 }}>
          <input type="checkbox" checked={f.required} onChange={e => setF({ ...f, required: e.target.checked })} />
          <span>Bắt buộc nhập khi ghi sự kiện</span>
        </label>
        <div style={{ marginTop: 12 }}><button type="button" className="btn sm" onClick={save}><Icon name="plus" size={14} /> Thêm KDE</button></div>
      </div>
    </Drawer>
  )
}

/* ── 4. GLN & Products with Slide-Over Detail Drawers ─────────────────────── */
function Glns() {
  const [rows, setRows] = useState([])
  const [f, setF] = useState({ name: '', code: '', type: 0, address: '' })
  const [selected, setSelected] = useState(null)
  const [msg, setMsg] = useState(null)

  const load = () => api.glns().then(r => setRows(r.data))
  useEffect(() => { load() }, [])

  const add = async () => {
    try {
      if (!f.name.trim()) return
      await api.createGln({ ...f, type: Number(f.type) })
      setF({ name: '', code: '', type: 0, address: '' })
      setMsg({ ok: true, text: 'Đã thêm địa điểm GLN.' })
      load()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  return (
    <>
      <Flash msg={msg} />
      <div className="card">
        <div className="card-header"><h1 className="card-title">Đăng ký địa điểm GS1 (GLN)</h1></div>
        <div className="row" style={{ alignItems: 'flex-end' }}>
          <Field label="Tên địa điểm *"><input placeholder="VD: Kho lạnh Bình Dương" value={f.name} onChange={e => setF({ ...f, name: e.target.value })} /></Field>
          <Field label="Loại"><select value={f.type} onChange={e => setF({ ...f, type: e.target.value })}>{GLNTYPES.map((t, i) => <option key={i} value={i}>{t}</option>)}</select></Field>
          <Field label="Địa chỉ"><input placeholder="VD: KCN VSIP, Bình Dương" value={f.address} onChange={e => setF({ ...f, address: e.target.value })} /></Field>
          <button type="button" className="btn sm" onClick={add}><Icon name="plus" size={14} /> Thêm GLN</button>
        </div>
      </div>

      <div className="card">
        <div className="card-header">
          <h2 className="card-title">Danh sách địa điểm GLN</h2>
          <div className="row" style={{ gap: 8 }}>
            <button type="button" className="btn ghost sm" onClick={() => api.exportTableExcel({
              title: 'Danh sach Dia diem GLN',
              fileName: 'MiniOrigin-GLN.xlsx',
              headers: ['Mã GLN-13', 'Tên địa điểm', 'Phân loại', 'Địa chỉ'],
              rows: rows.map(g => [g.code, g.name, g.type, g.address || ''])
            }).catch(e => setMsg({ ok: false, text: e.message }))}>
              <Icon name="file" size={14} /> Xuất Excel (.xlsx)
            </button>
            <button type="button" className="btn ghost sm" onClick={() => api.exportTablePdf({
              title: 'DANH SÁCH ĐỊA ĐIỂM CHUẨN GS1 (GLN)',
              fileName: 'MiniOrigin-GLN.pdf',
              headers: ['Mã GLN-13', 'Tên địa điểm', 'Phân loại', 'Địa chỉ'],
              rows: rows.map(g => [g.code, g.name, g.type, g.address || '—'])
            }).catch(e => setMsg({ ok: false, text: e.message }))}>
              <Icon name="printer" size={14} /> In / Tải PDF
            </button>
          </div>
        </div>
        <div className="table-wrap">
          <table>
            <thead><tr><th>Mã GLN-13</th><th>Tên địa điểm</th><th>Phân loại</th><th>Địa chỉ</th><th></th></tr></thead>
            <tbody>
              {rows.map(g => (
                <tr key={g.id} className="clickable" onClick={() => setSelected(g)}>
                  <td className="mono" style={{ fontWeight: 600 }}>{g.code}</td>
                  <td><strong>{g.name}</strong></td>
                  <td><span className="badge primary">{g.type}</span></td>
                  <td className="muted">{g.address || '—'}</td>
                  <td className="right"><span className="row-arrow">›</span></td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </div>

      {selected && (
        <Drawer title={selected.name} subtitle="Thông tin địa điểm chuẩn GS1" badge={<Badge text={selected.type} css="primary" />} onClose={() => setSelected(null)}>
          <div className="dl">
            <div className="dl-item"><span className="k">Mã GLN-13</span><span className="v mono">{selected.code}</span></div>
            <div className="dl-item"><span className="k">Phân loại</span><span className="v">{selected.type}</span></div>
            <div className="dl-item" style={{ gridColumn: '1 / -1' }}><span className="k">Địa chỉ chi tiết</span><span className="v">{selected.address || 'Chưa cập nhật'}</span></div>
          </div>
          <button type="button" className="btn ghost sm" onClick={() => navigator.clipboard?.writeText(selected.code)}>Sao chép mã GLN</button>
        </Drawer>
      )}
    </>
  )
}

function Products() {
  const nav = useNavigate()
  const [rows, setRows] = useState([])
  const [selected, setSelected] = useState(null)
  useEffect(() => { api.products().then(r => setRows(r.data)) }, [])

  return (
    <>
      <div className="card">
        <div className="card-header">
          <h1 className="card-title">Danh mục sản phẩm truy xuất</h1>
          <button type="button" className="btn sm" onClick={() => nav('/lots?new=1')}><Icon name="plus" size={14} /> Tạo lô từ sản phẩm</button>
        </div>
        <div className="table-wrap">
          <table>
            <thead><tr><th>Mã sản phẩm</th><th>Tên sản phẩm</th><th>Đơn vị tính</th><th></th></tr></thead>
            <tbody>
              {rows.map(p => (
                <tr key={p.id} className="clickable" onClick={() => setSelected(p)}>
                  <td className="mono">{p.code}</td>
                  <td><strong>{p.name}</strong></td>
                  <td className="muted">{p.unit || '—'}</td>
                  <td className="right"><span className="row-arrow">›</span></td>
                </tr>
              ))}
              {rows.length === 0 && <tr><td colSpan={4} className="muted" style={{ padding: 20 }}>Chưa có sản phẩm.</td></tr>}
            </tbody>
          </table>
        </div>
      </div>

      {selected && (
        <Drawer title={selected.name} subtitle={`Mã SP: ${selected.code}`} onClose={() => setSelected(null)}
          footer={<button type="button" className="btn sm" onClick={() => { setSelected(null); nav('/lots?new=1') }}>Tạo lô sản xuất mới</button>}>
          <div className="dl">
            <div className="dl-item"><span className="k">Mã sản phẩm</span><span className="v mono">{selected.code}</span></div>
            <div className="dl-item"><span className="k">Tên sản phẩm</span><span className="v">{selected.name}</span></div>
            <div className="dl-item"><span className="k">Đơn vị tính</span><span className="v">{selected.unit || '—'}</span></div>
          </div>
        </Drawer>
      )}
    </>
  )
}

/* ── 5. Public Trace & Genealogy ───────────────────────────────────────────── */
function TraceNode({ t, level = 0 }) {
  return (
    <div style={{ marginLeft: level * 20, borderLeft: level ? '2px solid var(--brand-border)' : 'none', paddingLeft: level ? 14 : 0 }}>
      <div className="card" style={{ marginBottom: 12 }}>
        <div className="row" style={{ justifyContent: 'space-between', marginBottom: 10 }}>
          <div className="row" style={{ gap: 8 }}>
            <strong style={{ fontSize: 15 }}>{t.product}</strong>
            <span className="badge primary mono">{t.code}</span>
            <span className="pill">{t.status}</span>
          </div>
          {t.origin && <span className="muted">Xuất xứ: {t.origin}</span>}
        </div>
        <div className="timeline">
          {t.events.map((e, i) => (
            <div key={i} className="tl-item">
              <div className="tl-dot" />
              <div><strong>{e.cte}</strong> {e.gln ? <span className="muted">@ {e.gln}</span> : ''} <span className="muted tnum" style={{ fontSize: 11.5 }}>{fmtDateTime(e.when)}</span></div>
              {e.kdes.length > 0 && (
                <div className="row" style={{ gap: 5, marginTop: 4 }}>
                  {e.kdes.map((k, j) => <span key={j} className="pill">{k.label}: {k.value}{k.unit || ''}</span>)}
                </div>
              )}
            </div>
          ))}
        </div>
      </div>
      {t.parents.map((p, i) => <TraceNode key={i} t={p} level={level + 1} />)}
    </div>
  )
}

function Trace() {
  const [searchParams] = useSearchParams()
  const [code, setCode] = useState(searchParams.get('code') || 'GAO-ST25-2026-A')
  const [res, setRes] = useState(null)
  const [err, setErr] = useState(null)

  const doTrace = async (targetCode) => {
    const c = (targetCode ?? code).trim()
    if (!c) return
    try { const r = await api.trace(c); setRes(r.data); setErr(null) }
    catch (e) { setErr(e.message); setRes(null) }
  }

  useEffect(() => {
    const qCode = searchParams.get('code')
    if (qCode) { setCode(qCode); doTrace(qCode) }
    else { doTrace('GAO-ST25-2026-A') }
  }, [searchParams])

  return (
    <>
      <div className="card">
        <div className="card-header"><h1 className="card-title">Tra cứu phả hệ & nguồn gốc công khai</h1></div>
        <div className="row" style={{ alignItems: 'flex-end' }}>
          <Field label="Nhập mã lô hoặc quét QR">
            <input value={code} onChange={e => setCode(e.target.value)} onKeyDown={e => e.key === 'Enter' && doTrace()} placeholder="VD: GAO-ST25-2026-A" />
          </Field>
          <button type="button" className="btn sm" onClick={() => doTrace()}><Icon name="search" size={14} /> Tra cứu phả hệ</button>
        </div>
      </div>
      {err && <Flash msg={{ ok: false, text: err }} />}
      {res && (
        <div className="card" style={{ background: 'var(--brand-soft)', borderColor: 'var(--brand-border)' }}>
          <div className="row" style={{ justifyContent: 'space-between', alignItems: 'center' }}>
            <div>
              <div className="muted" style={{ color: 'var(--brand)', fontWeight: 700, fontSize: 11.5, textTransform: 'uppercase' }}>Chứng nhận truy xuất nguồn gốc GS1</div>
              <h2 style={{ margin: '4px 0' }}>{res.product} — <span className="mono">{res.code}</span></h2>
              <div className="muted">Xuất xứ gốc: {res.origin || 'Theo chuỗi sự kiện'} · Phả hệ gồm {res.parents.length} lô nguyên liệu trực tiếp</div>
            </div>
            <LotQrSvg value={res.code} size={86} />
          </div>
        </div>
      )}
      {res && <TraceNode t={res} />}
    </>
  )
}

export default function App() {
  return (
    <Routes>
      <Route path="/" element={<Layout />}>
        <Route index element={<Dashboard />} />
        <Route path="lots" element={<Lots />} />
        <Route path="ctes" element={<Ctes />} />
        <Route path="glns" element={<Glns />} />
        <Route path="products" element={<Products />} />
        <Route path="trace" element={<Trace />} />
      </Route>
    </Routes>
  )
}
