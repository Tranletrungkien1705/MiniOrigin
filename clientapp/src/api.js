const base = '/api/v1'

async function req(path, opts = {}) {
  const res = await fetch(base + path, {
    headers: { 'Content-Type': 'application/json' },
    credentials: 'same-origin',
    ...opts,
    body: opts.body !== undefined ? JSON.stringify(opts.body) : undefined
  })
  const text = await res.text()
  let data = null
  try { data = text ? JSON.parse(text) : null } catch { data = { error: text } }
  if (!res.ok) throw new Error(data?.error || data?.msg || `Lỗi HTTP ${res.status}`)
  return { data, cache: res.headers.get('X-Cache') }
}

export async function downloadFile(url, opts = {}, fallbackName = 'export.bin') {
  const headers = {}
  if (opts.body !== undefined) headers['Content-Type'] = 'application/json'
  const res = await fetch(url, {
    credentials: 'same-origin',
    method: opts.method || 'GET',
    headers,
    body: opts.body !== undefined ? JSON.stringify(opts.body) : undefined
  })
  if (!res.ok) {
    let msg = `Lỗi xuất tệp HTTP ${res.status}`
    try {
      const data = await res.json()
      msg = data?.error || data?.message || msg
    } catch { /* ignore */ }
    throw new Error(msg)
  }
  const blob = await res.blob()
  const cd = res.headers.get('Content-Disposition') || ''
  const match = cd.match(/filename\*=UTF-8''([^;]+)|filename="?([^";]+)"?/i)
  const fileName = decodeURIComponent(match?.[1] || match?.[2] || fallbackName)
  const objUrl = URL.createObjectURL(blob)
  const a = document.createElement('a')
  a.href = objUrl
  a.download = fileName
  document.body.appendChild(a)
  a.click()
  a.remove()
  setTimeout(() => URL.revokeObjectURL(objUrl), 1500)
}

const qs = (obj) => {
  const sp = new URLSearchParams()
  Object.entries(obj || {}).forEach(([k, v]) => {
    if (v !== undefined && v !== null && v !== '') sp.set(k, String(v))
  })
  const s = sp.toString()
  return s ? `?${s}` : ''
}

export const api = {
  dashboard: () => req('/dashboard'),

  // Products & BOM
  products: (p) => req(`/products${qs(p)}`),
  createProduct: (b) => req('/products', { method: 'POST', body: b }),
  updateProduct: (id, b) => req(`/products/${id}`, { method: 'PUT', body: b }),
  deleteProduct: (id) => req(`/products/${id}`, { method: 'DELETE' }),
  productBom: (id) => req(`/products/${id}/bom`),
  addBomItem: (id, b) => req(`/products/${id}/bom`, { method: 'POST', body: b }),
  deleteBomItem: (bomId) => req(`/products/bom/${bomId}`, { method: 'DELETE' }),

  // CTE & KDE
  ctes: (p) => req(`/ctes${qs(p)}`),
  createCte: (b) => req('/ctes', { method: 'POST', body: b }),
  updateCte: (id, b) => req(`/ctes/${id}`, { method: 'PUT', body: b }),
  deleteCte: (id) => req(`/ctes/${id}`, { method: 'DELETE' }),
  addKde: (id, b) => req(`/ctes/${id}/kdes`, { method: 'POST', body: b }),
  updateKde: (id, kdeId, b) => req(`/ctes/${id}/kdes/${kdeId}`, { method: 'PUT', body: b }),
  deleteKde: (id, kdeId) => req(`/ctes/${id}/kdes/${kdeId}`, { method: 'DELETE' }),

  // GLNs
  glns: (p) => req(`/glns${qs(p)}`),
  createGln: (b) => req('/glns', { method: 'POST', body: b }),
  updateGln: (id, b) => req(`/glns/${id}`, { method: 'PUT', body: b }),
  deleteGln: (id) => req(`/glns/${id}`, { method: 'DELETE' }),

  // Lots & EPCIS
  lots: (p) => req(typeof p === 'string' ? `/lots${p ? `?q=${encodeURIComponent(p)}` : ''}` : `/lots${qs(p)}`),
  lot: (id) => req(`/lots/${id}`),
  createLot: (b) => req('/lots', { method: 'POST', body: b }),
  updateLot: (id, b) => req(`/lots/${id}`, { method: 'PUT', body: b }),
  deleteLot: (id) => req(`/lots/${id}`, { method: 'DELETE' }),
  setLotStatus: (id, status) => req(`/lots/${id}/status`, { method: 'POST', body: { status } }),
  addEvent: (id, b) => req(`/lots/${id}/events`, { method: 'POST', body: b }),
  link: (id, b) => req(`/lots/${id}/link`, { method: 'POST', body: b }),
  epcisTimeline: (p) => req(`/epcis/timeline${qs(p)}`),

  // FTA & HS Codes
  ftas: (p) => req(`/ftas${qs(p)}`),
  createFta: (b) => req('/ftas', { method: 'POST', body: b }),
  updateFta: (id, b) => req(`/ftas/${id}`, { method: 'PUT', body: b }),
  deleteFta: (id) => req(`/ftas/${id}`, { method: 'DELETE' }),
  hsCodes: (p) => req(`/hs-codes${qs(p)}`),
  createHsCode: (b) => req('/hs-codes', { method: 'POST', body: b }),
  updateHsCode: (id, b) => req(`/hs-codes/${id}`, { method: 'PUT', body: b }),
  deleteHsCode: (id) => req(`/hs-codes/${id}`, { method: 'DELETE' }),

  // C/O Form E / Form D Certificates & Multi-FTA RVC Engine + Dossier
  cos: (p) => req(`/co-certificates${qs(p)}`),
  co: (id) => req(`/co-certificates/${id}`),
  createCo: (b) => req('/co-certificates', { method: 'POST', body: b }),
  updateCo: (id, b) => req(`/co-certificates/${id}`, { method: 'PUT', body: b }),
  deleteCo: (id) => req(`/co-certificates/${id}`, { method: 'DELETE' }),
  verifyCoHs: (id, b) => req(`/co-certificates/${id}/verify-hs`, { method: 'POST', body: b }),
  calcCoRvc: (id, b) => req(`/co-certificates/${id}/calculate-rvc`, { method: 'POST', body: b }),
  approveCo: (id, b) => req(`/co-certificates/${id}/approve`, { method: 'POST', body: b || {} }),
  issueCo: (id, b) => req(`/co-certificates/${id}/issue`, { method: 'POST', body: b || {} }),
  rejectCo: (id, b) => req(`/co-certificates/${id}/reject`, { method: 'POST', body: b || {} }),
  updateCoDossier: (id, b) => req(`/co-certificates/${id}/dossier`, { method: 'POST', body: b }),
  evaluateRvc: (b) => req('/origin/evaluate-rvc', { method: 'POST', body: b }),
  simulateCumulation: (b) => req('/origin/simulate-cumulation', { method: 'POST', body: b }),
  lookupHsTariff: (p) => req(`/hs-codes/lookup${qs(p)}`),

  // Bộ tính RVC >= 40% & Hồ sơ e-C/O đa FTA (NĐ 31/2018/NĐ-CP)
  coRvcSummary: () => req('/co-rvc/summary'),
  coRvcDossiers: (p) => req(`/co-rvc/dossiers${qs(p)}`),
  coRvcDossier: (id) => req(`/co-rvc/dossiers/${id}`),
  coRvcCalculate: (b) => req('/co-rvc/calculate', { method: 'POST', body: b }),
  createCoRvcDossier: (b) => req('/co-rvc/dossiers', { method: 'POST', body: b }),
  verifyCoRvcCtc: (id, b) => req(`/co-rvc/dossiers/${id}/verify-ctc`, { method: 'POST', body: b }),
  issueCoRvcEco: (id, b) => req(`/co-rvc/dossiers/${id}/issue-eco`, { method: 'POST', body: b || {} }),
  batchIssueCoRvcEco: (b) => req('/co-rvc/dossiers/batch-issue', { method: 'POST', body: b }),

  // Customs Declarations (VNACCS)
  customs: (p) => req(`/customs${qs(p)}`),
  createCustoms: (b) => req('/customs', { method: 'POST', body: b }),
  updateCustoms: (id, b) => req(`/customs/${id}`, { method: 'PUT', body: b }),
  clearCustomsCoDebt: (id, b) => req(`/customs/${id}/clear`, { method: 'POST', body: b }),
  deleteCustoms: (id) => req(`/customs/${id}`, { method: 'DELETE' }),

  // Orgs
  orgs: (p) => req(`/orgs${qs(p)}`),
  createOrg: (b) => req('/orgs', { method: 'POST', body: b }),
  updateOrg: (id, b) => req(`/orgs/${id}`, { method: 'PUT', body: b }),
  deleteOrg: (id) => req(`/orgs/${id}`, { method: 'DELETE' }),
  switchOrg: (id) => req(`/orgs/${id}/switch`, { method: 'POST' }),
  rotateOrgKey: (id) => req(`/orgs/${id}/rotate-key`, { method: 'POST' }),

  // BI & Public Trace & Exports
  originBi: () => req('/reports/origin-bi'),
  trace: (code) => req(`/trace/${encodeURIComponent(code)}`),
  qrSvgUrl: (text) => `${base}/public/qr.svg?text=${encodeURIComponent(text || 'MINIORIGIN')}`,

  exportOriginExcel: () => downloadFile(`${base}/export/origin.xlsx`, {}, 'MiniOrigin-Traceability.xlsx'),
  exportOriginPdf: () => downloadFile(`${base}/export/origin.pdf`, {}, 'MiniOrigin-Traceability.pdf'),
  exportLotCertificatePdf: (id) => downloadFile(`${base}/export/lots/${id}/certificate.pdf`, {}, `MiniOrigin-Certificate-${id}.pdf`),
  exportCoCertificatePdf: (id) => downloadFile(`${base}/export/co/${id}/certificate.pdf`, {}, `MiniOrigin-CO-${id}.pdf`),
  exportCoDossierPdf: (id) => downloadFile(`${base}/export/co/${id}/dossier.pdf`, {}, `MiniOrigin-CO-Dossier-${id}.pdf`),
  getCoEcosysXml: async (id) => {
    const res = await fetch(`${base}/export/co/${id}/ecosys.xml`, { credentials: 'same-origin' })
    if (!res.ok) throw new Error(`Lỗi xuất XML ECOSYS (${res.status})`)
    return res.text()
  },
  exportBiExcel: () => downloadFile(`${base}/export/bi.xlsx`, {}, 'MiniOrigin-BI.xlsx'),
  exportBiPdf: () => downloadFile(`${base}/export/bi.pdf`, {}, 'MiniOrigin-BI.pdf'),
  exportTableExcel: (payload) => downloadFile(`${base}/export/table.xlsx`, { method: 'POST', body: payload }, payload?.fileName || 'miniorigin-table.xlsx'),
  exportTablePdf: (payload) => downloadFile(`${base}/export/table.pdf`, { method: 'POST', body: payload }, payload?.fileName || 'miniorigin-table.pdf')
}

export const fmtDate = (s) => s ? new Date(s).toLocaleDateString('vi-VN') : '—'
export const fmtDateTime = (s) => s ? new Date(s).toLocaleString('vi-VN') : '—'
export const fmtUsd = (n) => `$${Number(n || 0).toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`
export const fmtNum = (n) => Number(n || 0).toLocaleString('vi-VN', { maximumFractionDigits: 2 })

export const GLNTYPES = ['Trang trại', 'Nhà máy', 'Kho', 'Cửa hàng', 'Vận chuyển', 'Cảng biển', 'Cửa khẩu']
export const LOTSTATUSES = ['Đang mở', 'Đã xuất', 'Đã bán', 'Thu hồi']
export const CO_STATUSES = [
  { value: 0, label: 'Nháp (Draft)', css: 'secondary' },
  { value: 1, label: 'Đã kiểm HS Code', css: 'info' },
  { value: 2, label: 'Đạt RVC (>=40%)', css: 'primary' },
  { value: 3, label: 'Đã phê duyệt', css: 'warning' },
  { value: 4, label: 'Đã cấp C/O', css: 'success' },
  { value: 5, label: 'Từ chối', css: 'danger' },
  { value: 6, label: 'Đã thu hồi', css: 'danger' }
]
export const BIZ_STEPS = ['Commissioning', 'Packing', 'Shipping', 'Customs', 'Receiving', 'Inspecting']
export const parseKde = (json) => { try { return Object.entries(JSON.parse(json || '{}')) } catch { return [] } }
