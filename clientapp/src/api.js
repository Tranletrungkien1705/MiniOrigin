const base = '/api/v1'

async function req(path, opts = {}) {
  const res = await fetch(base + path, {
    headers: { 'Content-Type': 'application/json' },
    credentials: 'same-origin',
    ...opts,
    body: opts.body ? JSON.stringify(opts.body) : undefined
  })
  const text = await res.text()
  let data = null
  try { data = text ? JSON.parse(text) : null } catch { data = { error: text } }
  if (!res.ok) throw new Error(data?.error || `Lỗi ${res.status}`)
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

export const api = {
  dashboard: () => req('/dashboard'),
  ctes: () => req('/ctes'),
  createCte: (b) => req('/ctes', { method: 'POST', body: b }),
  addKde: (id, b) => req(`/ctes/${id}/kdes`, { method: 'POST', body: b }),
  glns: () => req('/glns'),
  createGln: (b) => req('/glns', { method: 'POST', body: b }),
  products: () => req('/products'),
  lots: (q) => req(`/lots${q ? `?q=${encodeURIComponent(q)}` : ''}`),
  lot: (id) => req(`/lots/${id}`),
  createLot: (b) => req('/lots', { method: 'POST', body: b }),
  setLotStatus: (id, status) => req(`/lots/${id}/status`, { method: 'POST', body: { status } }),
  addEvent: (id, b) => req(`/lots/${id}/events`, { method: 'POST', body: b }),
  link: (id, b) => req(`/lots/${id}/link`, { method: 'POST', body: b }),
  trace: (code) => req(`/trace/${encodeURIComponent(code)}`),
  exportOriginExcel: () => downloadFile(`${base}/export/origin.xlsx`, {}, 'MiniOrigin-Traceability.xlsx'),
  exportOriginPdf: () => downloadFile(`${base}/export/origin.pdf`, {}, 'MiniOrigin-Traceability.pdf'),
  exportLotCertificatePdf: (id) => downloadFile(`${base}/export/lots/${id}/certificate.pdf`, {}, `MiniOrigin-Certificate-${id}.pdf`),
  exportTableExcel: (payload) => downloadFile(`${base}/export/table.xlsx`, { method: 'POST', body: payload }, payload?.fileName || 'miniorigin-table.xlsx'),
  exportTablePdf: (payload) => downloadFile(`${base}/export/table.pdf`, { method: 'POST', body: payload }, payload?.fileName || 'miniorigin-table.pdf')
}

export const fmtDate = (s) => s ? new Date(s).toLocaleDateString('vi-VN') : '—'
export const fmtDateTime = (s) => s ? new Date(s).toLocaleString('vi-VN') : '—'
export const GLNTYPES = ['Trang trại', 'Nhà máy', 'Kho', 'Cửa hàng', 'Vận chuyển']
export const LOTSTATUSES = ['Đang mở', 'Đã xuất', 'Đã bán', 'Thu hồi']
export const parseKde = (json) => { try { return Object.entries(JSON.parse(json || '{}')) } catch { return [] } }
