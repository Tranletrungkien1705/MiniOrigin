import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { Routes, Route, NavLink, Outlet, useLocation, useNavigate } from 'react-router-dom'
import { api } from './api'
import { Icon, Modal } from './components/Ui'
import { VinaAppSwitcherButton, VinaNotifBell, VinaRowDetailHost, VinaCopilotDrawer, VinaPageExportProvider, useVinaPageExportContext, VinaLanguageSwitcher, getSsoAuthority, setSsoAuthority } from './vinacore-ui/index.js'
import { Dashboard, Lots } from './pages/DashboardLots'
import { CoCertificates, EpcisTimeline, OriginBi } from './pages/CoEpcisBi'
import CoDetailPage from './pages/CoDetailPage'
import LotDetailPage from './pages/LotDetailPage'
import { Products, Glns, Ctes, FtasHs, Orgs, Trace } from './pages/MastersTrace'
import { RvcSimulatorPage } from './pages/RvcSimulatorPage'
import { CustomsPage } from './pages/CustomsPage'

const MODULES = [
  {
    key: 'overview', label: 'Tổng quan & BI', icon: 'dash', path: '/',
    match: (p) => p === '/' || p.startsWith('/reports') || p.startsWith('/masters/orgs'),
    subs: [
      { to: '/', label: 'Tổng quan Luồng C/O FTA', icon: 'dash', end: true, group: 'Báo cáo & Quản trị' },
      { to: '/reports', label: 'Tiết kiệm thuế & Độ nhạy tỷ lệ nội địa', icon: 'bar', group: 'Báo cáo & Quản trị' },
      { to: '/masters/orgs', label: 'Quản lý tổ chức', icon: 'org', group: 'Báo cáo & Quản trị' }
    ]
  },
  {
    key: 'catalog', label: 'Đầu vào FTA & BOM', icon: 'list', path: '/masters/ftas',
    match: (p) => p.startsWith('/masters/ftas') || p.startsWith('/products') || p.startsWith('/glns'),
    subs: [
      { to: '/masters/ftas', label: 'Hiệp định FTA, Mã HS & Quy tắc xuất xứ', icon: 'globe', group: 'Chuẩn bị & Danh mục' },
      { to: '/products', label: 'Định mức nguyên vật liệu', icon: 'tag', group: 'Chuẩn bị & Danh mục' },
      { to: '/glns', label: 'Địa điểm chuẩn GS1', icon: 'pin', group: 'Chuẩn bị & Danh mục' }
    ]
  },
  {
    key: 'ops', label: 'RVC, C/O & Hải quan', icon: 'cert', path: '/co-certificates',
    match: (p) => p.startsWith('/rvc-simulator') || p.startsWith('/co-certificates') || p.startsWith('/co/') || p.startsWith('/customs') || p.startsWith('/lots'),
    subs: [
      { to: '/rvc-simulator', label: 'Tính tỷ lệ nội địa (≥40%)', icon: 'sliders', group: 'Xử lý hồ sơ C/O' },
      { to: '/co-certificates', label: 'Duyệt & cấp giấy chứng nhận C/O', icon: 'cert', group: 'Xử lý hồ sơ C/O' },
      { to: '/customs', label: 'Hải quan & C/O nợ 30 ngày', icon: 'shield', group: 'Xử lý hồ sơ C/O' },
      { to: '/lots', label: 'Quản lý Lô & Phả hệ GS1', icon: 'box', group: 'Xử lý hồ sơ C/O' }
    ]
  },
  {
    key: 'trace', label: 'Truy hồi & Recall', icon: 'search', path: '/trace',
    match: (p) => p.startsWith('/epcis') || p.startsWith('/ctes') || p.toLowerCase().startsWith('/trace'),
    subs: [
      { to: '/trace', label: 'Truy hồi & Khóa lô thu hồi', icon: 'search', group: 'Truy hồi & Kiểm soát chất lượng' },
      { to: '/epcis', label: 'Nhật ký sự kiện chuỗi cung ứng', icon: 'activity', group: 'Truy hồi & Kiểm soát chất lượng' },
      { to: '/ctes', label: 'Chuẩn Sự kiện (CTE & KDE)', icon: 'list', group: 'Truy hồi & Kiểm soát chất lượng' }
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
  const [sidebarCollapsed, setSidebarCollapsed] = useState(false)
  const [ssoError, setSsoError] = useState(() => {
    try { return new URLSearchParams(window.location.search).get('sso_error') || '' } catch { return '' }
  })
  // mặc định đóng hết nhóm; chỉ mở khi người dùng bấm
  const [openGroups, setOpenGroups] = useState({})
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
    ssoAuthority: getSsoAuthority(),
    ssoLoginUrl: '/api/auth/sso/login',
    ssoRegisterUrl: '',
    ssoPortalUrl: ''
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
        if (data?.ssoAuthority) setSsoAuthority(data.ssoAuthority)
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
    if (params.get('sso_error')) {
      params.delete('sso_error')
      const clean = `${window.location.pathname}${params.toString() ? `?${params}` : ''}${window.location.hash}`
      window.history.replaceState({}, '', clean)
    }
  }, [])

  const isPublicRoute = /^\/(verify|public)/i.test(loc.pathname)

  const ssoRetrying = Boolean(
    ssoError &&
      (() => {
        try {
          return sessionStorage.getItem('vc_sso_retried') !== '1'
        } catch {
          return false
        }
      })()
  )

  useEffect(() => {
    if (session.authenticated) {
      try { sessionStorage.removeItem('vc_sso_retried') } catch {}
      return
    }
    if (isPublicRoute || !session.checked) return
    if (!ssoError) {
      startSsoLogin()
      return
    }
    try {
      if (sessionStorage.getItem('vc_sso_retried') !== '1') {
        const t = setTimeout(() => {
          try { sessionStorage.setItem('vc_sso_retried', '1') } catch {}
          startSsoLogin()
        }, 1200)
        return () => clearTimeout(t)
      }
    } catch {}
  }, [isPublicRoute, session.checked, session.authenticated, ssoError, startSsoLogin])

  useEffect(() => { setMobileNavOpen(false) }, [loc.pathname])

  const activeMod = useMemo(() => MODULES.find(m => m.match(loc.pathname)) || MODULES[0], [loc.pathname])
  const activeSub = useMemo(() => {
    if (loc.pathname.startsWith('/co/')) {
      return { label: loc.pathname === '/co/new' ? 'Lập Hồ sơ C/O mới' : 'Chi tiết Hồ sơ C/O' }
    }
    if (loc.pathname.startsWith('/lots/')) {
      return { label: loc.pathname === '/lots/new' ? 'Tạo Lô sản xuất mới' : 'Chi tiết Lô & Phả hệ GS1' }
    }
    return ALL_SUBS.find(s => loc.pathname === s.to || (s.to !== '/' && loc.pathname.startsWith(s.to))) || activeMod.subs[0]
  }, [activeMod, loc.pathname])

  const toggleGroup = (g) => setOpenGroups(cur => ({ ...cur, [g]: !cur[g] }))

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
      { label: 'Mô phỏng tỷ lệ nội địa đa hiệp định', cat: 'Nghiệp vụ', to: '/rvc-simulator' },
      { label: 'Quản lý Tờ khai Hải quan VNACCS & Nợ C/O', cat: 'Nghiệp vụ', to: '/customs' },
      { label: 'Quản lý Lô sản xuất & Phả hệ', cat: 'Nghiệp vụ', to: '/lots' },
      { label: 'Tạo lô sản xuất mới', cat: 'Thao tác', to: '/lots?new=1' },
      { label: 'Nhật ký sự kiện chuỗi cung ứng', cat: 'Nghiệp vụ', to: '/epcis' },
      { label: 'Tra cứu nguồn gốc & QR công khai', cat: 'Công khai', to: '/trace' },
      { label: 'Danh mục sản phẩm & định mức', cat: 'Danh mục dùng chung', to: '/products' },
      { label: 'Địa điểm chuẩn GS1', cat: 'Danh mục dùng chung', to: '/glns' },
      { label: 'Loại sự kiện chuẩn (CTE & KDE)', cat: 'Danh mục dùng chung', to: '/ctes' },
      { label: 'Hiệp định FTA & Bảng HS Code PSR', cat: 'Danh mục dùng chung', to: '/masters/ftas' },
      { label: 'Quản trị Tổ chức & Chuyển tổ chức', cat: 'Danh mục dùng chung', to: '/masters/orgs' }
    ]
    const q = cmdQ.trim().toLowerCase()
    return q ? all.filter(x => x.label.toLowerCase().includes(q) || x.cat.toLowerCase().includes(q)) : all
  }, [cmdQ])

  const filteredSubs = SIDEBAR_TIERS.filter(s => !subFilter || `${s.label} ${s.group}`.toLowerCase().includes(subFilter.toLowerCase()))
  const navGroups = filteredSubs.reduce((acc, s) => {
    const last = acc[acc.length - 1]
    if (last && last.group === s.group) last.items.push(s)
    else acc.push({ group: s.group, items: [s] })
    return acc
  }, [])
  const searching = subFilter.trim().length > 0

  const EXPORT_ROUTES = ['/lots', '/co-certificates', '/co', '/customs', '/epcis', '/reports', '/products', '/glns', '/ctes', '/masters/ftas', '/masters/products', '/masters/glns', '/masters/ctes']
  const exportAllowed = EXPORT_ROUTES.some(r => loc.pathname === r || loc.pathname.startsWith(`${r}/`))
  const canExcel = exportAllowed && !!exportConfig?.onExportExcel
  const canPdf = exportAllowed && !!exportConfig?.onExportPdf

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

  const ssoAuthority = (session?.ssoAuthority || getSsoAuthority() || '').replace(/\/+$/, '')
  const ssoPortalUrl = session?.ssoPortalUrl || `${ssoAuthority}/portal`
  const ssoRegisterUrl = session?.ssoRegisterUrl || `${ssoAuthority}/register`
  const copilotRoleLabel = (session?.authenticated && session?.roles?.length) ? session.roles.join(', ') : originRole

  if (!isPublicRoute) {
    if (!session.checked || (!session.authenticated && (!ssoError || ssoRetrying))) {
      return (
        <div style={{ minHeight: '100dvh', display: 'grid', placeItems: 'center', background: '#0f172a', color: '#e2e8f0', padding: 24, textAlign: 'center' }}>
          <div style={{ fontSize: 15, fontWeight: 600 }}>Đang đồng bộ phiên đăng nhập tập trung MiniSSO...</div>
        </div>
      )
    }
    if (!session.authenticated) {
      return (
        <div style={{ minHeight: '100dvh', display: 'grid', placeItems: 'center', background: '#0f172a', padding: 24 }}>
          <div className="card" style={{ maxWidth: 420, width: '100%', textAlign: 'center', marginBottom: 0 }}>
            <h2 className="card-title" style={{ marginBottom: 8 }}>MiniOrigin</h2>
            <p className="muted" style={{ marginBottom: 16 }}>
              Đăng nhập tập trung MiniSSO chưa hoàn tất ({ssoError}). Vui lòng thử lại.
            </p>
            <div style={{ display: 'grid', gap: 10 }}>
              <button type="button" className="btn" onClick={startSsoLogin}>Đăng nhập qua MiniSSO</button>
            </div>
          </div>
        </div>
      )
    }
  }

  return (
    <div className={`vc-shell ${sidebarCollapsed ? 'sidebar-collapsed' : ''}`}>
      <VinaRowDetailHost />
      <header className="vc-topbar">
        <div className="vc-topbar-left">
          <button type="button" className="mobile-menu-btn" aria-label="Mở menu" aria-expanded={mobileNavOpen} onClick={() => setMobileNavOpen(o => !o)}>
            <Icon name="menu" size={20} />
          </button>
          <button
            type="button"
            className="vc-tb-btn vc-tb-icon vc-sidebar-toggle"
            title={sidebarCollapsed ? 'Mở rộng menu trái' : 'Thu gọn menu trái'}
            aria-label={sidebarCollapsed ? 'Mở rộng menu trái' : 'Thu gọn menu trái'}
            aria-pressed={sidebarCollapsed}
            onClick={() => setSidebarCollapsed(c => !c)}
          >
            <Icon name={sidebarCollapsed ? 'panelLeftOpen' : 'panelLeftClose'} size={18} />
          </button>
          <VinaAppSwitcherButton />
          <div className="vc-brand" onClick={() => nav('/')}>
            <div className="vc-brand-mark"><Icon name="brand" size={18} /></div>
            <div>
              <div className="vc-brand-name">MiniOrigin</div>
              <div className="vc-brand-sub">Truy xuất nguồn gốc · C/O FTA</div>
            </div>
          </div>

          <div className="vc-top-context">
            <span className="vc-top-context-group">{activeMod.label}</span>
            <span style={{ color: '#94a3b8' }}>/</span>
            <strong>{activeSub?.label}</strong>
          </div>
        </div>

        <div className="vc-top-right">
          <VinaNotifBell />
          <VinaLanguageSwitcher />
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
                href={ssoRegisterUrl}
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
        <aside className={`vc-sidebar ${sidebarCollapsed ? 'collapsed' : ''} ${mobileNavOpen ? 'mobile-open' : ''}`}>
          <div className="vc-sidebar-head">
            <span className="vc-sidebar-title">Danh mục &amp; Nghiệp vụ</span>
            <button type="button" className="vc-sidebar-close" aria-label="Đóng menu" onClick={() => setMobileNavOpen(false)}>
              ✕
            </button>
          </div>
          <div className="vc-sidebar-search">
            <input placeholder="Lọc màn hình / Master..." value={subFilter} onChange={e => setSubFilter(e.target.value)} />
          </div>
          <nav className="vc-subnav" aria-label="Menu chức năng">
            {navGroups.map(g => {
              const isOpen = searching || Boolean(openGroups[g.group])
              return (
                <div key={g.group} className="vc-nav-section">
                  <button type="button" className="vc-nav-group vc-nav-group-btn" aria-expanded={isOpen} onClick={() => toggleGroup(g.group)}>
                    <span>{g.group}</span>
                    <span className="vc-nav-group-chev" aria-hidden="true">
                      <Icon name={isOpen ? 'chevronDown' : 'chevronRight'} size={15} />
                    </span>
                  </button>
                  {isOpen && g.items.map(s => (
                    <NavLink key={s.to} to={s.to} end={s.end} onClick={() => setMobileNavOpen(false)} className={({ isActive }) => `vc-sublink ${isActive ? 'active' : ''}`}>
                      <Icon name={s.icon} size={15} />
                      <span>{s.label}</span>
                    </NavLink>
                  ))}
                </div>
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
              {canExcel && (
                <button type="button" className="btn ghost sm" disabled={!!exportBusy} onClick={() => handleScreenExport('xlsx')} title={`Xuất Excel (.xlsx) · ${exportConfig?.title || activeSub?.label || ''}`}>
                  <Icon name="file" size={14} /> {exportBusy === 'xlsx' ? 'Đang xuất...' : 'Xuất Excel (.xlsx)'}
                </button>
              )}
              {canPdf && (
                <button type="button" className="btn ghost sm" disabled={!!exportBusy} onClick={() => handleScreenExport('pdf')} title={`In / Tải PDF · ${exportConfig?.title || activeSub?.label || ''}`}>
                  <Icon name="printer" size={14} /> {exportBusy === 'pdf' ? 'Đang tạo...' : 'In / Tải PDF'}
                </button>
              )}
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
              <button type="button" className="btn sm" onClick={() => nav('/lots/new')}>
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
            <div className="dl-item"><span className="k">Tổ chức</span><span className="v"><b>{session?.tenant || 'Chưa chọn tổ chức'}</b></span></div>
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
          <Route path="lots/new" element={<LotDetailPage />} />
          <Route path="lots/:code" element={<LotDetailPage />} />
          <Route path="co-certificates" element={<CoCertificates />} />
          <Route path="co/new" element={<CoDetailPage />} />
          <Route path="co/:coNumber" element={<CoDetailPage />} />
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
