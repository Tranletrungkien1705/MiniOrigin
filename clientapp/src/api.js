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
  trace: (code) => req(`/trace/${encodeURIComponent(code)}`)
}

export const fmtDate = (s) => s ? new Date(s).toLocaleDateString('vi-VN') : '—'
export const fmtDateTime = (s) => s ? new Date(s).toLocaleString('vi-VN') : '—'
export const GLNTYPES = ['Trang trại', 'Nhà máy', 'Kho', 'Cửa hàng', 'Vận chuyển']
export const LOTSTATUSES = ['Đang mở', 'Đã xuất', 'Đã bán', 'Thu hồi']
export const parseKde = (json) => { try { return Object.entries(JSON.parse(json || '{}')) } catch { return [] } }
