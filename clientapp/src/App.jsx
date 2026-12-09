import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { Routes, Route, NavLink, Outlet, useLocation, useNavigate } from 'react-router-dom'
import { api } from './api'
import { Icon, Modal } from './components/Ui'
import { VinaCopilotDrawer, VinaPageExportProvider, useVinaPageExportContext } from './vinacore-ui/index.js'
import { Dashboard, Lots } from './pages/DashboardLots'
import { CoCertificates, EpcisTimeline, OriginBi } from './pages/CoEpcisBi'
import { Products, Glns, Ctes, FtasHs, Orgs, Trace } from './pages/MastersTrace'
import { RvcSimulatorPage } from './pages/RvcSimulatorPage'
import { CustomsPage } from './pages/CustomsPage'

const MODULES = [
  {
    key: 'overview', label: 'Tổng quan & BI', icon: 'dash', path: '/',
    match: (p) => p === '/' || p.startsWith('/reports') || p.startsWith('/masters/orgs'),
    subs: [
      { to: '/', label: 'Tổng quan Luồng C/O FTA', icon: 'dash', end: true, group: 'Tầng 4 · BI & Quản trị (B7)' },
      { to: '/reports', label: 'Tiết kiệm Thuế & Độ nhạy RVC', icon: 'bar', group: 'Tầng 4 · BI & Quản trị (B7)' },
      { to: '/masters/orgs', label: 'Tổ chức / Multi-Tenant', icon: 'org', group: 'Tầng 4 · BI & Quản trị (B7)' }
    ]
  },
  {
    key: 'catalog', label: 'Đầu vào FTA & BOM', icon: 'list', path: '/masters/ftas',
    match: (p) => p.startsWith('/masters/ftas') || p.startsWith('/products') || p.startsWith('/glns'),
    subs: [
      { to: '/masters/ftas', label: 'B1 · 6 FTA, Mã HS & PSR', icon: 'globe', group: 'Tầng 1 · Chuẩn bị & Danh mục (B1–B2)' },
      { to: '/products', label: 'B2 · Định mức BOM & VOM/VNM', icon: 'tag', group: 'Tầng 1 · Chuẩn bị & Danh mục (B1–B2)' },
      { to: '/glns', label: 'Địa điểm GS1 (GLN-13)', icon: 'pin', group: 'Tầng 1 · Chuẩn bị & Danh mục (B1–B2)' }
    ]
  },
  {
    key: 'ops', label: 'RVC, C/O & Hải quan', icon: 'cert', path: '/co-certificates',
    match: (p) => p.startsWith('/rvc-simulator') || p.startsWith('/co-certificates') || p.startsWith('/customs') || p.startsWith('/lots'),
    subs: [
      { to: '/rvc-simulator', label: 'B3 · Cân bằng KL & RVC ≥40%', icon: 'sliders', group: 'Tầng 2 · Xử lý RVC & C/O (B3–B5)' },
      { to: '/co-certificates', label: 'B4 · Duyệt 4 mắt & C/O ECOSYS', icon: 'cert', group: 'Tầng 2 · Xử lý RVC & C/O (B3–B5)' },
      { to: '/customs', label: 'B5 · Hải quan & Nợ C/O 30d', icon: 'shield', group: 'Tầng 2 · Xử lý RVC & C/O (B3–B5)' },
      { to: '/lots', label: 'Quản lý Lô & Phả hệ GS1', icon: 'box', group: 'Tầng 2 · Xử lý RVC & C/O (B3–B5)' }
    ]
  },
  {
    key: 'trace', label: 'Truy hồi & Recall', icon: 'search', path: '/trace',
    match: (p) => p.startsWith('/epcis') || p.startsWith('/ctes') || p.toLowerCase().startsWith('/trace'),
    subs: [
      { to: '/trace', label: 'B6 · Truy hồi & Khóa Lô Recall', icon: 'search', group: 'Tầng 3 · Truy hồi QA/QC & EPCIS (B6)' },
      { to: '/epcis', label: 'Chuỗi sự kiện EPCIS Hash', icon: 'activity', group: 'Tầng 3 · Truy hồi QA/QC & EPCIS (B6)' },
      { to: '/ctes', label: 'Chuẩn Sự kiện (CTE & KDE)', icon: 'list', group: 'Tầng 3 · Truy hồi QA/QC & EPCIS (B6)' }
    ]
  }
]

const SIDEBAR_TIERS = [
  ...MODULES[1].subs,
  ...MODULES[2].subs,
  ...MODULES[3].subs,
  ...MODULES[0].subs
]

const ALL_SUBS = MODULES.flatMap(m => m.subs)

function Layout({ orgState, reloadOrgs }) {
  const loc = useLocation()
  const nav = useNavigate()
  const [collapsed, setCollapsed] = useState(false)
  const [mobileNavOpen, setMobileNavOpen] = useState(false)
  const [subFilter, setSubFilter] = useState('')
  const [cmdOpen, setCmdOpen] = useState(false)
  const [cmdQ, setCmdQ] = useState('')
  const [originRole, setOriginRole] = useState('Xuất nhập khẩu')
  const [session, setSession] = useState({
    authenticated: false,
    checked: false,
    name: null,
    email: null,
    tenant: null,
    roles: [],
    ssoAuthority: 'https://minisso.onrender.com',
    ssoLoginUrl: '/api/auth/sso/login',
    ssoRegisterUrl: 'https://minisso.onrender.com/register',
    ssoPortalUrl: 'https://minisso.onrender.com/portal'
  })
  const [sessionModalOpen, setSessionModalOpen] = useState(false)
  const [flashMsg, setFlashMsg] = useState(null)
  const [exportBusy, setExportBusy] = useState('')
  const cmdDownOnBackdrop = useRef(false)
  const { exportConfig } = useVinaPageExportContext()

  const flash = useCallback((ok, text) => {
    setFlashMsg({ ok, text })
    setTimeout(() => {
      setFlashMsg(cur => (cur?.text === text ? null : cur))
    }, 5500)
  }, [])

  const startSsoLogin = useCallback(() => {
    const returnTo = `${window.location.pathname}${window.location.search}${window.location.hash}`
    const base = session?.ssoLoginUrl || '/api/auth/sso/login'
    window.location.assign(`${base}?returnTo=${encodeURIComponent(returnTo)}`)
  }, [session?.ssoLoginUrl])

  const fetchSession = useCallback(async () => {
    try {
      const r = await fetch('/api/auth/session', { credentials: 'same-origin' })
      if (r.ok) {
        const data = await r.json()
        setSession(prev => ({ ...prev, ...data, checked: true }))
        return data
      }
    } catch {}
    setSession(prev => ({ ...prev, authenticated: false, checked: true }))
    return null
  }, [])

  const handleLogout = async () => {
    let ssoLogoutUrl = null
    try {
      const res = await fetch('/api/auth/logout', { method: 'POST', credentials: 'same-origin' })
      const data = await res.json().catch(() => ({}))
      ssoLogoutUrl = data?.ssoLogoutUrl || null
    } catch {}
    setSession(prev => ({ ...prev, authenticated: false, checked: true, name: null, email: null, tenant: null, roles: [] }))
    if (ssoLogoutUrl) {
      window.location.assign(ssoLogoutUrl)
    }
  }

  const syncWorkspaceRole = async (nextRole) => {
    setOriginRole(nextRole)
    await fetch('/api/v1/auth/workspace-session', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      credentials: 'same-origin',
      body: JSON.stringify({ role: nextRole, fullName: `Chuyên viên ${nextRole}`, email: 'xnk@miniorigin.vn' })
    }).catch(() => {})
  }

  useEffect(() => {
    syncWorkspaceRole(originRole)
    fetchSession()
  }, [])

  useEffect(() => {
    const params = new URLSearchParams(window.location.search)
    const ssoErr = params.get('sso_error')
    if (ssoErr) {
      flash(false, `Đăng nhập tập trung MiniSSO chưa hoàn tất (${ssoErr}). Vui lòng bấm Đăng nhập MiniSSO để thử lại.`)
      params.delete('sso_error')
      const clean = `${window.location.pathname}${params.toString() ? `?${params}` : ''}`
      window.history.replaceState({}, '', clean)
    }
  }, [flash])

  useEffect(() => { setMobileNavOpen(false) }, [loc.pathname])

  const activeMod = useMemo(() => MODULES.find(m => m.match(loc.pathname)) || MODULES[0], [loc.pathname])
  const activeSub = useMemo(() => ALL_SUBS.find(s => loc.pathname === s.to || (s.to !== '/' && loc.pathname.startsWith(s.to))) || activeMod.subs[0], [activeMod, loc.pathname])

  useEffect(() => {
    const h = (e) => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') {
        e.preventDefault(); setCmdOpen(o => !o); setCmdQ('')
      } else if (e.key === 'Escape') {
        setCmdOpen(false)
        setSessionModalOpen(false)
        setMobileNavOpen(false)
      }
    }
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [])

  const cmdItems = useMemo(() => {
    const all = [
      { label: 'Bảng điều khiển tổng quan', cat: 'Điều hành', to: '/' },
      { label: 'Báo cáo Origin Compliance BI', cat: 'Điều hành', to: '/reports' },
      { label: 'Quy trình Chứng nhận C/O Form E / Form D', cat: 'Nghiệp vụ', to: '/co-certificates' },
      { label: 'Mô phỏng RVC Đa FTA & Cộng gộp BOM', cat: 'Nghiệp vụ', to: '/rvc-simulator' },
      { label: 'Quản lý Tờ khai Hải quan VNACCS & Nợ C/O', cat: 'Nghiệp vụ', to: '/customs' },
      { label: 'Quản lý Lô sản xuất & Phả hệ', cat: 'Nghiệp vụ', to: '/lots' },
      { label: 'Tạo lô sản xuất mới', cat: 'Thao tác', to: '/lots?new=1' },
      { label: 'Chuỗi sự kiện EPCIS CTE Timeline', cat: 'Nghiệp vụ', to: '/epcis' },
      { label: 'Tra cứu nguồn gốc & QR công khai', cat: 'Công khai', to: '/trace' },
      { label: 'Danh mục Sản phẩm & BOM RVC', cat: 'Master Data', to: '/products' },
      { label: 'Địa điểm chuẩn GS1 (GLN-13)', cat: 'Master Data', to: '/glns' },
      { label: 'Loại sự kiện chuẩn (CTE & KDE)', cat: 'Master Data', to: '/ctes' },
      { label: 'Hiệp định FTA & Bảng HS Code PSR', cat: 'Master Data', to: '/masters/ftas' },
      { label: 'Quản trị Tổ chức & Chuyển Tenant', cat: 'Master Data', to: '/masters/orgs' }
    ]
    const q = cmdQ.trim().toLowerCase()
    return q ? all.filter(x => x.label.toLowerCase().includes(q) || x.cat.toLowerCase().includes(q)) : all
  }, [cmdQ])

  const filteredSubs = SIDEBAR_TIERS.filter(s => !subFilter || `${s.label} ${s.group}`.toLowerCase().includes(subFilter.toLowerCase()))

  const handleOrgSwitch = async (id) => {
    await api.switchOrg(id)
    window.location.reload()
  }

  const handleScreenExport = async (kind) => {
    if (exportBusy) return
    const handler = kind === 'xlsx' ? exportConfig?.onExportExcel : exportConfig?.onExportPdf
    if (!handler) {
      flash(false, `Màn hình "${activeSub?.label || 'hiện tại'}" chưa sẵn sàng dữ liệu để xuất ${kind.toUpperCase()}.`)
      return
    }
    setExportBusy(kind)
    try {
      await handler()
      flash(true, `Đã xuất ${kind === 'xlsx' ? 'Excel (.xlsx)' : 'PDF (.pdf)'} cho màn hình: ${exportConfig?.title || activeSub?.label}.`)
    } catch (e) {
      flash(false, e?.message || 'Xuất tệp thất bại.')
    } finally {
      setExportBusy('')
    }
  }

  const ssoAuthority = session?.ssoAuthority || 'https://minisso.onrender.com'
  const ssoPortalUrl = session?.ssoPortalUrl || `${ssoAuthority}/portal`
  const copilotRoleLabel = (session?.authenticated && session?.roles?.length) ? session.roles.join(', ') : originRole

  return (
    <div className="vc-shell">
      <header className="vc-topbar">
        <button type="button" className="mobile-menu-btn" aria-label="Mở menu" onClick={() => setMobileNavOpen(o => !o)}>
          <Icon name="menu" size={20} />
        </button>
        <div className="vc-brand" onClick={() => nav('/')}>
          <div className="vc-brand-mark"><Icon name="brand" size={18} /></div>
          <div>
            <div className="vc-brand-name">MiniOrigin</div>
            <div className="vc-brand-sub">GS1 · EPCIS · C/O FTA</div>
          </div>
        </div>

        <div className="vc-top-context">
          <span className="vc-top-context-group">{activeMod.label}</span>
          <span style={{ color: 'rgba(255,255,255,0.45)' }}>/</span>
          <strong>{activeSub?.label}</strong>
        </div>

        <div className="vc-top-right">
          {orgState.items?.length > 0 && (
            <select
              aria-label="Chuyển tổ chức"
              className="vc-org-select"
              value={orgState.currentOrgId || ''}
              onChange={e => handleOrgSwitch(e.target.value)}
            >
              {orgState.items.map(o => <option key={o.id} value={o.id}>{o.name}</option>)}
            </select>
          )}
          <button
            type="button"
            className="vc-top-btn export"
            disabled={!!exportBusy || !exportConfig?.onExportExcel}
            onClick={() => handleScreenExport('xlsx')}
            title={`Xuất Excel (.xlsx) · ${exportConfig?.title || activeSub?.label || ''}`}
          >
            <Icon name="file" size={13} /> <span>{exportBusy === 'xlsx' ? 'Đang xuất...' : 'Xuất Excel (.xlsx)'}</span>
          </button>
          <button
            type="button"
            className="vc-top-btn export"
            disabled={!!exportBusy || !exportConfig?.onExportPdf}
            onClick={() => handleScreenExport('pdf')}
            title={`In / Tải PDF · ${exportConfig?.title || activeSub?.label || ''}`}
          >
            <Icon name="printer" size={13} /> <span>{exportBusy === 'pdf' ? 'Đang tạo...' : 'In / Tải PDF'}</span>
          </button>
          <button type="button" className="vc-top-btn" onClick={() => { setCmdOpen(true); setCmdQ('') }}>
            <Icon name="search" size={13} /> <span className="vc-kbd">Ctrl+K</span>
          </button>
          {session.authenticated ? (
            <>
              <button type="button" className="vc-top-btn" onClick={() => setSessionModalOpen(true)}>
                {session.tenant ? `[${session.tenant}] ` : ''}{session.name || session.email || 'Tài khoản'}
              </button>
              <button type="button" className="vc-top-btn" onClick={handleLogout}>
                Đăng xuất
              </button>
            </>
          ) : (
            <>
              <button type="button" className="vc-top-btn" onClick={startSsoLogin}>
                Đăng nhập MiniSSO
              </button>
              <a
                className="vc-top-btn"
                href={session.ssoRegisterUrl || 'https://minisso.onrender.com/register'}
                target="_blank"
                rel="noreferrer"
              >
                Đăng ký
              </a>
            </>
          )}
        </div>
      </header>

      <div className="vc-body">
        {mobileNavOpen && <div className="mobile-nav-backdrop" onClick={() => setMobileNavOpen(false)} />}
        <aside className={`vc-sidebar ${collapsed ? 'collapsed' : ''} ${mobileNavOpen ? 'mobile-open' : ''}`}>
          <div className="vc-sidebar-head">
            <span className="vc-sidebar-title">Danh mục &amp; Nghiệp vụ</span>
            <button type="button" className="vc-collapse-btn" onClick={() => setCollapsed(c => !c)} aria-label="Thu gọn menu">
              <Icon name="menu" size={15} />
            </button>
            <button type="button" className="vc-sidebar-close" aria-label="Đóng menu" onClick={() => setMobileNavOpen(false)}>
              ✕
            </button>
          </div>
          <div className="vc-sidebar-search">
            <input placeholder="Lọc màn hình / Master..." value={subFilter} onChange={e => setSubFilter(e.target.value)} />
          </div>
          <nav className="vc-subnav" aria-label="Menu chức năng">
            {filteredSubs.map((s, idx) => {
              const showGroup = idx === 0 || filteredSubs[idx - 1].group !== s.group
              return (
                <React.Fragment key={s.to}>
                  {showGroup && <div className="vc-nav-group">{s.group}</div>}
                  <NavLink to={s.to} end={s.end} onClick={() => setMobileNavOpen(false)} className={({ isActive }) => `vc-sublink ${isActive ? 'active' : ''}`}>
                    <Icon name={s.icon} size={15} />
                    <span>{s.label}</span>
                  </NavLink>
                </React.Fragment>
              )
            })}
          </nav>
          <div className="vc-sidebar-foot">
            <a href={ssoPortalUrl} target="_blank" rel="noreferrer" style={{ color: 'var(--brand)', fontWeight: 600, textDecoration: 'none' }}>
              ← Cổng 39 App
            </a>
            <span className="badge primary">PRO</span>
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
              <select
                aria-label="Vai trò phiên làm việc"
                value={originRole}
                onChange={e => syncWorkspaceRole(e.target.value)}
                style={{ width: 'auto', padding: '4px 8px', fontSize: 12, fontWeight: 600 }}
              >
                <option value="Xuất nhập khẩu">Vai trò: Xuất nhập khẩu</option>
                <option value="Hải quan">Vai trò: Hải quan</option>
                <option value="Admin">Vai trò: Admin</option>
                <option value="Guest">Vai trò: Guest</option>
              </select>
              <button type="button" className="btn ghost sm" onClick={() => nav('/co-certificates')}>
                <Icon name="cert" size={14} /> Hồ sơ C/O
              </button>
              <button type="button" className="btn sm" onClick={() => nav('/lots?new=1')}>
                <Icon name="plus" size={14} /> Tạo lô mới
              </button>
            </div>
          </div>
          <div className="content-body">
            {flashMsg && (
              <div className={`flash ${flashMsg.ok ? 'ok' : 'err'}`}>
                <span>{flashMsg.text}</span>
                <button type="button" className="btn xs gray" onClick={() => setFlashMsg(null)}>Đóng</button>
              </div>
            )}
            <Outlet context={{ flash }} />
          </div>
        </main>
      </div>

      {sessionModalOpen && (
        <Modal
          title="Tài khoản & Tổ chức (MiniSSO Tập trung)"
          small
          onClose={() => setSessionModalOpen(false)}
          footer={
            <>
              <button
                type="button"
                className="btn danger sm"
                onClick={() => {
                  setSessionModalOpen(false)
                  handleLogout()
                }}
              >
                Đăng xuất SSO
              </button>
              <a
                href={`${ssoAuthority}/privacy-consent`}
                target="_blank"
                rel="noreferrer"
                className="btn ghost sm"
                style={{ textDecoration: 'none' }}
              >
                Quản trị tài khoản &amp; NĐ 13
              </a>
              <button type="button" className="btn sm" onClick={() => setSessionModalOpen(false)}>Đóng</button>
            </>
          }
        >
          <div className="dl" style={{ marginBottom: 0 }}>
            <div className="dl-item"><span className="k">Tổ chức (Tenant)</span><span className="v"><b>{session?.tenant || 'VinaCore'}</b></span></div>
            <div className="dl-item"><span className="k">Người dùng</span><span className="v">{session?.name || '—'}</span></div>
            <div className="dl-item"><span className="k">Email</span><span className="v">{session?.email || '—'}</span></div>
            <div className="dl-item"><span className="k">Vai trò</span><span className="v mono">{(session?.roles || []).join(', ') || 'User'}</span></div>
          </div>
        </Modal>
      )}

      <VinaCopilotDrawer
        key={session?.email || originRole}
        botName="OriginCopilot"
        ssoLoginUrl="/api/auth/sso/login"
        roleLabel={copilotRoleLabel}
        providerLabel="Gemini 3.5 Flash"
        welcomeMessage="Xin chào! Tôi là OriginCopilot (Gemini 3.5 Flash AI v1.2.0) — trợ lý Xuất nhập khẩu & Hải quan của MiniOrigin. Hãy hỏi đánh giá RVC đa FTA (ATIGA/ACFTA/EVFTA), tra cứu thuế HS Code, nợ C/O 30 ngày hoặc tạo hồ sơ C/O nháp (có Thẻ Xác Nhận)."
        onActionConfirmed={() => window.dispatchEvent(new CustomEvent('miniorigin-refresh'))}
        suggestedPrompts={[
          'Kiểm tra quy tắc RVC đa FTA (ATIGA, ACFTA, EVFTA) cho sản phẩm SP-DEN-01',
          'Tra cứu biểu thuế và hạn ngạch mã HS Code',
          'Danh sách tờ khai hải quan đang nợ C/O 30 ngày',
          'Tạo hồ sơ C/O nháp Form E (ACFTA) cho lô GAO-ST25-2026-A xuất sang CN'
        ]}
      />

      {cmdOpen && (
        <div
          className="modal-bg"
          onMouseDown={e => { cmdDownOnBackdrop.current = e.target === e.currentTarget }}
          onClick={e => {
            if (cmdDownOnBackdrop.current && e.target === e.currentTarget) setCmdOpen(false)
            cmdDownOnBackdrop.current = false
          }}
        >
          <div className="modal cmd-modal">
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

export default function App() {
  const [orgState, setOrgState] = useState({ currentOrgId: '', items: [] })
  const reloadOrgs = () => api.orgs().then(r => setOrgState(r.data)).catch(() => {})
  useEffect(() => { reloadOrgs() }, [])

  return (
    <VinaPageExportProvider>
      <Routes>
        <Route path="/" element={<Layout orgState={orgState} reloadOrgs={reloadOrgs} />}>
          <Route index element={<Dashboard />} />
          <Route path="lots" element={<Lots />} />
          <Route path="co-certificates" element={<CoCertificates />} />
          <Route path="rvc-simulator" element={<RvcSimulatorPage />} />
          <Route path="customs" element={<CustomsPage />} />
          <Route path="epcis" element={<EpcisTimeline />} />
          <Route path="reports" element={<OriginBi />} />
          <Route path="products" element={<Products />} />
          <Route path="glns" element={<Glns />} />
          <Route path="ctes" element={<Ctes />} />
          <Route path="masters/products" element={<Products />} />
          <Route path="masters/glns" element={<Glns />} />
          <Route path="masters/ctes" element={<Ctes />} />
          <Route path="masters/ftas" element={<FtasHs />} />
          <Route path="masters/orgs" element={<Orgs onSwitched={reloadOrgs} />} />
          <Route path="trace" element={<Trace />} />
          <Route path="trace/:code" element={<Trace />} />
          <Route path="Trace" element={<Trace />} />
          <Route path="Trace/:code" element={<Trace />} />
        </Route>
      </Routes>
    </VinaPageExportProvider>
  )
}
