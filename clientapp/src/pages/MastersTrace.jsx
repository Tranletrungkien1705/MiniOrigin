import React, { useEffect, useState } from 'react'
import { useNavigate, useParams, useSearchParams } from 'react-router-dom'
import { api, fmtDateTime, fmtUsd, GLNTYPES } from '../api'
import { Icon, Badge, Flash, Field, Modal, Drawer, QrImg, Pager } from '../components/Ui'
import { useVinaPageExport } from '../vinacore-ui/index.js'

function splitMediaList(raw = '') {
  const s = String(raw || '').trim()
  if (!s) return []
  return s.split(/(?:\r?\n|;\s*(?=https?:|data:|\/)|(?<!base64),\s*(?=https?:|data:|\/))/i).map(x => x.trim()).filter(Boolean)
}

function isVideoMediaSrc(src = '') {
  const s = String(src || '').trim()
  return /^data:video\//i.test(s) || /\.(mp4|webm|mov|m4v)(\?|$)/i.test(s)
}

function isPdfMediaSrc(src = '') {
  const s = String(src || '').trim()
  return /^data:application\/pdf/i.test(s) || /\.pdf(\?|$)/i.test(s)
}

function buildProductSvgDataUrl(code = '', name = '') {
  const c = String(code || 'GS1').slice(0, 12).replace(/[<>&"']/g, '')
  const n = String(name || 'Sản phẩm GS1').slice(0, 22).replace(/[<>&"']/g, '')
  const svg = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 160 100"><defs><linearGradient id="g" x1="0" y1="0" x2="1" y2="1"><stop offset="0%" stop-color="#ecfdf5"/><stop offset="100%" stop-color="#a7f3d0"/></linearGradient></defs><rect width="160" height="100" rx="12" fill="url(#g)" stroke="#065f46" stroke-opacity="0.35"/><text x="14" y="40" font-family="Segoe UI,Arial,sans-serif" font-size="15" font-weight="800" fill="#065f46">${c}</text><text x="14" y="64" font-family="Segoe UI,Arial,sans-serif" font-size="10.5" font-weight="600" fill="#1e293b">${n}</text></svg>`
  return `data:image/svg+xml;utf8,${encodeURIComponent(svg)}`
}

/* ── Products & BOM Master ────────────────────────────────────────────────── */
export function Products() {
  const nav = useNavigate()
  const [data, setData] = useState({ items: [], totalCount: 0, page: 1, pageSize: 15, totalPages: 1 })
  const [q, setQ] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [selected, setSelected] = useState(null)
  const [editing, setEditing] = useState(null)
  const [showCreate, setShowCreate] = useState(false)
  const [msg, setMsg] = useState(null)

  const load = async (p = page, ps = pageSize) => {
    const r = await api.products({ q, page: p, pageSize: ps })
    setData(r.data)
  }
  useEffect(() => { load(page, pageSize) }, [page, pageSize])

  const rows = data.items || []

  useVinaPageExport({
    title: 'Danh mục Sản phẩm & Định mức NVL (BOM RVC)',
    onExportExcel: () => api.exportTableExcel({
      title: 'Danh mục Sản phẩm GS1 & BOM',
      fileName: 'MiniOrigin-Products.xlsx',
      headers: ['Mã SP', 'GTIN-14', 'Tên sản phẩm', 'HS Code', 'Nhóm', 'ĐVT', 'FOB ($)', 'Quy tắc xuất xứ'],
      rows: rows.map(p => [p.code, p.gtin14 || '', p.name, p.hsCode || '', p.category, p.unit || '', p.fobUnitPrice, p.defaultOriginRule])
    }),
    onExportPdf: () => api.exportTablePdf({
      title: 'DANH MỤC SẢN PHẨM TRUY XUẤT GS1',
      fileName: 'MiniOrigin-Products.pdf',
      headers: ['Mã SP', 'Tên sản phẩm', 'HS Code', 'ĐVT', 'FOB ($)', 'Quy tắc'],
      rows: rows.map(p => [p.code, p.name, p.hsCode || '—', p.unit || '—', fmtUsd(p.fobUnitPrice), p.defaultOriginRule])
    })
  }, [rows])

  const del = async (e, id, name) => {
    e.stopPropagation()
    if (!confirm(`Xóa sản phẩm ${name}?`)) return
    try {
      const r = await api.deleteProduct(id)
      setMsg({ ok: true, text: r.data.msg })
      load()
    } catch (err) { setMsg({ ok: false, text: err.message }) }
  }

  return (
    <>
      <Flash msg={msg} />
      <div className="card">
        <div className="card-header">
          <div>
            <h1 className="card-title">Danh mục Sản phẩm & Định mức NVL (BOM RVC)</h1>
            <div className="muted">Quản lý GTIN-14, HS Code, Quy tắc xuất xứ (PSR) và tỷ trọng NVL đầu vào VOM/VNM</div>
          </div>
          <div className="row">
            <button type="button" className="btn sm" onClick={() => setShowCreate(true)}><Icon name="plus" size={14} /> Thêm sản phẩm</button>
          </div>
        </div>

        <div className="filter-bar">
          <div className="f-item" style={{ maxWidth: 320 }}>
            <label>Tìm theo mã SP, tên sản phẩm, HS Code</label>
            <input placeholder="VD: SP-DEN-01, 9405..." value={q} onChange={e => setQ(e.target.value)} onKeyDown={e => e.key === 'Enter' && (setPage(1), load(1, pageSize))} />
          </div>
          <button type="button" className="btn ghost sm" onClick={() => { setPage(1); load(1, pageSize) }}><Icon name="search" size={14} /> Tìm kiếm</button>
        </div>

        <div className="table-wrap">
          <table>
            <thead><tr><th>Ảnh</th><th>Mã SP / GTIN-14</th><th>Tên sản phẩm</th><th>Nhóm hàng</th><th>HS Code</th><th className="right">FOB ($)</th><th>Quy tắc PSR</th><th>ĐVT</th><th className="right">Thao tác</th></tr></thead>
            <tbody>
              {rows.map(p => (
                <tr key={p.id} className="clickable" onClick={() => setSelected(p)}>
                  <td>
                    <img
                      src={splitMediaList(p.imageUrl)[0] || buildProductSvgDataUrl(p.code, p.name)}
                      alt={p.name}
                      style={{ width: 52, height: 34, objectFit: 'cover', borderRadius: 6, border: '1px solid var(--border)', display: 'block', background: '#ecfdf5' }}
                      onError={e => {
                        const fb = buildProductSvgDataUrl(p.code, p.name)
                        if (e.currentTarget.src !== fb) e.currentTarget.src = fb
                      }}
                    />
                  </td>
                  <td>
                    <div className="mono" style={{ fontWeight: 700 }}>{p.code}</div>
                    {p.gtin14 && <div className="mono muted" style={{ fontSize: 10.5 }}>{p.gtin14}</div>}
                  </td>
                  <td><strong>{p.name}</strong></td>
                  <td><span className="pill">{p.category}</span></td>
                  <td className="mono">{p.hsCode || '—'}</td>
                  <td className="right tnum">{fmtUsd(p.fobUnitPrice)}</td>
                  <td><Badge text={p.defaultOriginRule || 'RVC(40%)'} css="primary" /></td>
                  <td className="muted">{p.unit || '—'}</td>
                  <td className="right" onClick={e => e.stopPropagation()}>
                    <div className="row" style={{ justifyContent: 'flex-end', gap: 5 }}>
                      <button type="button" className="btn gray xs" title="Sửa" onClick={() => setEditing(p)}><Icon name="edit" size={12} /></button>
                      <button type="button" className="btn gray xs" title="Xóa" onClick={e => del(e, p.id, p.name)}><Icon name="trash" size={12} /></button>
                    </div>
                  </td>
                </tr>
              ))}
              {rows.length === 0 && <tr><td colSpan={9} className="muted" style={{ padding: 20 }}>Chưa có sản phẩm.</td></tr>}
            </tbody>
          </table>
        </div>
        <Pager page={data.page} pageSize={pageSize} totalCount={data.totalCount} totalPages={data.totalPages}
          onPage={setPage} onPageSize={(ps) => { setPageSize(ps); setPage(1) }} />
      </div>

      {selected && <ProductBomDrawer product={selected} onClose={() => setSelected(null)} onSaved={() => load()} onCreateLot={() => { setSelected(null); nav('/lots?new=1') }} />}
      {(showCreate || editing) && (
        <ProductModal initial={editing} onClose={() => { setShowCreate(false); setEditing(null) }}
          onSaved={(text) => { setShowCreate(false); setEditing(null); setMsg({ ok: true, text }); load() }} />
      )}
    </>
  )
}

function ProductBomDrawer({ product, onClose, onSaved, onCreateLot }) {
  const [bom, setBom] = useState([])
  const [f, setF] = useState({ componentName: '', componentHsCode: '', originCountryCode: 'VN', isOriginating: true, qtyPerUnit: 1, unitCost: 1 })
  const [imageDraft, setImageDraft] = useState(product.imageUrl || '')
  const [mediaDraft, setMediaDraft] = useState(product.mediaUrls || '')
  const [savingMedia, setSavingMedia] = useState(false)
  const [msg, setMsg] = useState(null)

  const loadBom = () => api.productBom(product.id).then(r => setBom(r.data))
  useEffect(() => {
    loadBom()
    setImageDraft(product.imageUrl || '')
    setMediaDraft(product.mediaUrls || '')
  }, [product.id])

  const saveMedia = async () => {
    setSavingMedia(true)
    try {
      await api.updateProduct(product.id, {
        code: product.code,
        gtin14: product.gtin14,
        name: product.name,
        hsCode: product.hsCode,
        category: product.category,
        unit: product.unit,
        netWeightKg: product.netWeightKg,
        standardYieldPct: product.standardYieldPct,
        defaultOriginRule: product.defaultOriginRule,
        fobUnitPrice: product.fobUnitPrice,
        imageUrl: imageDraft,
        mediaUrls: mediaDraft,
        isActive: product.isActive,
      })
      setMsg({ ok: true, text: 'Đã lưu ảnh, video và tài liệu PDF cho sản phẩm.' })
      onSaved?.()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
    finally { setSavingMedia(false) }
  }

  const readFileTo = (ev, setter, append = false) => {
    const file = ev.target.files?.[0]
    ev.target.value = ''
    if (!file) return
    const rd = new FileReader()
    rd.onload = () => {
      const val = String(rd.result || '')
      setter(prev => (append && prev ? `${prev}\n${val}` : val))
    }
    rd.readAsDataURL(file)
  }

  const add = async () => {
    try {
      if (!f.componentName.trim()) return
      await api.addBomItem(product.id, { ...f, qtyPerUnit: Number(f.qtyPerUnit), unitCost: Number(f.unitCost) })
      setF({ componentName: '', componentHsCode: '', originCountryCode: 'VN', isOriginating: true, qtyPerUnit: 1, unitCost: 1 })
      setMsg({ ok: true, text: 'Đã thêm cấu thành BOM.' })
      loadBom()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }
  const remove = async (id) => {
    try { await api.deleteBomItem(id); loadBom() } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const vnm = bom.filter(x => !x.isOriginating).reduce((s, x) => s + x.qtyPerUnit * x.unitCost, 0)
  const vom = bom.filter(x => x.isOriginating).reduce((s, x) => s + x.qtyPerUnit * x.unitCost, 0)
  const rvcPct = product.fobUnitPrice > 0 ? (((product.fobUnitPrice - vnm) / product.fobUnitPrice) * 100).toFixed(1) : '—'
  const primaryImg = splitMediaList(imageDraft)[0] || buildProductSvgDataUrl(product.code, product.name)
  const mediaList = splitMediaList(mediaDraft)

  return (
    <Drawer title={product.name} subtitle={`Mã SP: ${product.code} · HS ${product.hsCode || 'N/A'}`}
      footer={<button type="button" className="btn sm" onClick={onCreateLot}>Tạo lô sản xuất từ sản phẩm</button>} onClose={onClose}>
      <Flash msg={msg} />
      <div style={{ display: 'flex', gap: 12, alignItems: 'center', marginBottom: 12, padding: 10, borderRadius: 10, border: '1px solid var(--border)', background: 'var(--surface-subtle)' }}>
        <img
          src={primaryImg}
          alt={product.name}
          style={{ width: 96, height: 64, objectFit: 'cover', borderRadius: 8, border: '1px solid var(--border)', background: '#ecfdf5', flexShrink: 0 }}
          onError={e => {
            const fb = buildProductSvgDataUrl(product.code, product.name)
            if (e.currentTarget.src !== fb) e.currentTarget.src = fb
          }}
        />
        <div style={{ flex: 1, minWidth: 0 }}>
          <div style={{ fontWeight: 700, fontSize: 14 }}>{product.name}</div>
          <div className="muted mono" style={{ fontSize: 12 }}>{product.code} · {product.gtin14 || 'Chưa có GTIN-14'}</div>
        </div>
      </div>
      <div className="dl">
        <div className="dl-item"><span className="k">GTIN-14</span><span className="v mono">{product.gtin14 || '—'}</span></div>
        <div className="dl-item"><span className="k">FOB đơn vị</span><span className="v tnum">{fmtUsd(product.fobUnitPrice)}</span></div>
        <div className="dl-item"><span className="k">BOM VOM / VNM</span><span className="v tnum">{fmtUsd(vom)} / {fmtUsd(vnm)}</span></div>
        <div className="dl-item"><span className="k">RVC Ước tính BOM</span><span className="v tnum" style={{ color: Number(rvcPct) >= 40 ? 'var(--ok)' : 'var(--warn)' }}>{rvcPct}%</span></div>
      </div>

      <div className="section-h">Ảnh sản phẩm, Video kiểm định &amp; Hồ sơ PDF</div>
      <div className="card" style={{ background: 'var(--surface-subtle)', marginBottom: 14 }}>
        <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap', alignItems: 'center', marginBottom: 8 }}>
          <input style={{ flex: 1, minWidth: 200 }} value={imageDraft} onChange={e => setImageDraft(e.target.value)} placeholder="URL ảnh sản phẩm (https://, data:image/...)" />
          <label className="btn ghost xs" style={{ margin: 0, cursor: 'pointer' }}>
            + Chọn ảnh
            <input type="file" accept="image/*" style={{ display: 'none' }} onChange={ev => readFileTo(ev, setImageDraft, false)} />
          </label>
        </div>
        <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap', alignItems: 'center', marginBottom: 8 }}>
          <input style={{ flex: 1, minWidth: 200 }} value={mediaDraft} onChange={e => setMediaDraft(e.target.value)} placeholder="URL Video MP4/WebM hoặc Tài liệu PDF (ngăn cách ; hoặc xuống dòng)" />
          <label className="btn ghost xs" style={{ margin: 0, cursor: 'pointer' }}>
            + Chọn Video / PDF
            <input type="file" accept="video/mp4,video/webm,.pdf,application/pdf,image/*" style={{ display: 'none' }} onChange={ev => readFileTo(ev, setMediaDraft, true)} />
          </label>
          <button type="button" className="btn sm" disabled={savingMedia} onClick={saveMedia}>{savingMedia ? 'Đang lưu...' : 'Lưu Media'}</button>
        </div>
        {mediaList.length > 0 && (
          <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap', marginTop: 8 }}>
            {mediaList.map((src, i) =>
              isVideoMediaSrc(src) ? (
                <video key={i} src={src} controls preload="metadata" style={{ width: '100%', maxHeight: 210, borderRadius: 10, background: '#0f172a' }} />
              ) : isPdfMediaSrc(src) ? (
                <a key={i} href={src} target="_blank" rel="noreferrer" className="btn ghost xs">Tài liệu PDF #{i + 1} ↗</a>
              ) : (
                <img key={i} src={src} alt={`Ảnh SP ${i + 1}`} style={{ width: 96, height: 64, objectFit: 'cover', borderRadius: 8, border: '1px solid var(--border)' }} />
              )
            )}
          </div>
        )}
      </div>

      <div className="section-h">Định mức nguyên phụ liệu cấu thành (BOM)</div>
      <div className="table-wrap" style={{ marginBottom: 14 }}>
        <table>
          <thead><tr><th>Nguyên vật liệu / Cụm chi tiết</th><th>HS</th><th>Xuất xứ</th><th className="right">SL</th><th className="right">Đơn giá ($)</th><th></th></tr></thead>
          <tbody>
            {bom.map(b => (
              <tr key={b.id}>
                <td><strong>{b.componentName}</strong></td>
                <td className="mono">{b.componentHsCode || '—'}</td>
                <td><Badge text={`${b.originCountryCode} · ${b.isOriginating ? 'VOM' : 'VNM'}`} css={b.isOriginating ? 'success' : 'warning'} /></td>
                <td className="right tnum">{b.qtyPerUnit}</td>
                <td className="right tnum">{fmtUsd(b.unitCost)}</td>
                <td className="right"><button type="button" className="btn gray xs" onClick={() => remove(b.id)}><Icon name="trash" size={11} /></button></td>
              </tr>
            ))}
            {bom.length === 0 && <tr><td colSpan={6} className="muted">Chưa khai báo BOM cho sản phẩm này.</td></tr>}
          </tbody>
        </table>
      </div>

      <div className="card" style={{ background: 'var(--surface-subtle)', marginBottom: 0 }}>
        <div className="section-h" style={{ marginTop: 0 }}>Thêm thành phần BOM</div>
        <div className="form-grid">
          <Field label="Tên nguyên liệu *"><input value={f.componentName} onChange={e => setF({ ...f, componentName: e.target.value })} placeholder="VD: Chip LED, Hợp kim VN" /></Field>
          <Field label="HS thành phần"><input value={f.componentHsCode} onChange={e => setF({ ...f, componentHsCode: e.target.value })} placeholder="VD: 8541.41" /></Field>
          <Field label="Nước xuất xứ"><input value={f.originCountryCode} onChange={e => setF({ ...f, originCountryCode: e.target.value })} /></Field>
          <Field label="Nhóm xuất xứ FTA">
            <select value={f.isOriginating ? '1' : '0'} onChange={e => setF({ ...f, isOriginating: e.target.value === '1' })}>
              <option value="1">VOM (Có xuất xứ nội khối/VN)</option>
              <option value="0">VNM (Ngoài FTA / Nhập khẩu)</option>
            </select>
          </Field>
          <Field label="Định mức SL"><input type="number" step="0.01" value={f.qtyPerUnit} onChange={e => setF({ ...f, qtyPerUnit: e.target.value })} /></Field>
          <Field label="Chi phí/đơn vị (USD)"><input type="number" step="0.01" value={f.unitCost} onChange={e => setF({ ...f, unitCost: e.target.value })} /></Field>
        </div>
        <div style={{ marginTop: 10 }}><button type="button" className="btn sm" onClick={add}><Icon name="plus" size={14} /> Thêm vào BOM</button></div>
      </div>
    </Drawer>
  )
}

function ProductModal({ initial, onClose, onSaved }) {
  const [f, setF] = useState({
    code: initial?.code || '', gtin14: initial?.gtin14 || '', name: initial?.name || '',
    hsCode: initial?.hsCode || '', category: initial?.category || 'Điện tử', unit: initial?.unit || 'cái',
    fobUnitPrice: initial?.fobUnitPrice ?? 0, defaultOriginRule: initial?.defaultOriginRule || 'RVC(40%)',
    netWeightKg: initial?.netWeightKg ?? 1, standardYieldPct: initial?.standardYieldPct ?? 98,
    imageUrl: initial?.imageUrl || '', mediaUrls: initial?.mediaUrls || '', isActive: initial?.isActive ?? true
  })
  const [err, setErr] = useState('')
  const save = async () => {
    try {
      if (!f.name.trim()) { setErr('Cần tên sản phẩm.'); return }
      const payload = { ...f, fobUnitPrice: Number(f.fobUnitPrice), netWeightKg: Number(f.netWeightKg), standardYieldPct: Number(f.standardYieldPct) }
      const r = initial ? await api.updateProduct(initial.id, payload) : await api.createProduct(payload)
      onSaved(r.data.msg || 'Đã lưu sản phẩm.')
    } catch (e) { setErr(e.message) }
  }
  return (
    <Modal title={initial ? `Sửa sản phẩm ${initial.code}` : 'Thêm sản phẩm mới'} onClose={onClose} footer={
      <><button type="button" className="btn gray sm" onClick={onClose}>Hủy</button><button type="button" className="btn sm" onClick={save}>Lưu sản phẩm</button></>
    }>
      {err && <Flash msg={{ ok: false, text: err }} />}
      <div className="form-grid">
        <Field label="Mã SP"><input disabled={!!initial} value={f.code} onChange={e => setF({ ...f, code: e.target.value })} placeholder="VD: SP-DEN-09" /></Field>
        <Field label="GTIN-14"><input value={f.gtin14} onChange={e => setF({ ...f, gtin14: e.target.value })} placeholder="14 chữ số GS1" /></Field>
        <Field label="Tên sản phẩm *"><input value={f.name} onChange={e => setF({ ...f, name: e.target.value })} /></Field>
        <Field label="HS Code"><input value={f.hsCode} onChange={e => setF({ ...f, hsCode: e.target.value })} placeholder="VD: 9405.21.90" /></Field>
        <Field label="Nhóm hàng"><input value={f.category} onChange={e => setF({ ...f, category: e.target.value })} /></Field>
        <Field label="Đơn vị tính"><input value={f.unit} onChange={e => setF({ ...f, unit: e.target.value })} /></Field>
        <Field label="Đơn giá FOB (USD)"><input type="number" step="0.01" value={f.fobUnitPrice} onChange={e => setF({ ...f, fobUnitPrice: e.target.value })} /></Field>
        <Field label="Quy tắc xuất xứ PSR"><input value={f.defaultOriginRule} onChange={e => setF({ ...f, defaultOriginRule: e.target.value })} /></Field>
        <div style={{ gridColumn: '1 / -1' }}>
          <label>Ảnh sản phẩm (URL hoặc chọn tệp)</label>
          <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap', alignItems: 'center' }}>
            <input style={{ flex: 1, minWidth: 220 }} value={f.imageUrl} onChange={e => setF({ ...f, imageUrl: e.target.value })} placeholder="Dán URL ảnh PNG/JPG/SVG hoặc chọn tệp..." />
            <label className="btn ghost sm" style={{ margin: 0, cursor: 'pointer' }}>
              + Chọn ảnh
              <input type="file" accept="image/*" style={{ display: 'none' }} onChange={ev => {
                const file = ev.target.files?.[0]; ev.target.value = ''; if (!file) return
                const rd = new FileReader(); rd.onload = () => setF(p => ({ ...p, imageUrl: String(rd.result || '') })); rd.readAsDataURL(file)
              }} />
            </label>
          </div>
          {f.imageUrl && (
            <img src={splitMediaList(f.imageUrl)[0] || f.imageUrl} alt="Xem trước sản phẩm" style={{ marginTop: 8, maxWidth: 160, maxHeight: 100, objectFit: 'cover', borderRadius: 8, border: '1px solid var(--border)' }} />
          )}
        </div>
        <div style={{ gridColumn: '1 / -1' }}>
          <label>Video MP4 / Hồ sơ PDF chứng nhận xuất xứ</label>
          <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap', alignItems: 'center' }}>
            <input style={{ flex: 1, minWidth: 220 }} value={f.mediaUrls} onChange={e => setF({ ...f, mediaUrls: e.target.value })} placeholder="Dán URL Video MP4/WebM hoặc PDF (ngăn cách ; hoặc xuống dòng)..." />
            <label className="btn ghost sm" style={{ margin: 0, cursor: 'pointer' }}>
              + Chọn Video / PDF
              <input type="file" accept="video/mp4,video/webm,.pdf,application/pdf,image/*" style={{ display: 'none' }} onChange={ev => {
                const file = ev.target.files?.[0]; ev.target.value = ''; if (!file) return
                const rd = new FileReader(); rd.onload = () => { const v = String(rd.result || ''); setF(p => ({ ...p, mediaUrls: p.mediaUrls ? `${p.mediaUrls}\n${v}` : v })) }; rd.readAsDataURL(file)
              }} />
            </label>
          </div>
          {f.mediaUrls && (
            <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap', marginTop: 8 }}>
              {splitMediaList(f.mediaUrls).map((src, i) =>
                isVideoMediaSrc(src) ? (
                  <video key={i} src={src} controls preload="metadata" style={{ maxWidth: 280, maxHeight: 160, borderRadius: 8, background: '#0f172a' }} />
                ) : isPdfMediaSrc(src) ? (
                  <a key={i} href={src} target="_blank" rel="noreferrer" className="btn ghost xs">Tài liệu PDF #{i + 1} ↗</a>
                ) : (
                  <img key={i} src={src} alt={`Tệp ${i + 1}`} style={{ width: 96, height: 64, objectFit: 'cover', borderRadius: 8, border: '1px solid var(--border)' }} />
                )
              )}
            </div>
          )}
        </div>
      </div>
    </Modal>
  )
}

/* ── GLN Locations Master ─────────────────────────────────────────────────── */
export function Glns() {
  const [data, setData] = useState({ items: [], totalCount: 0, page: 1, pageSize: 15, totalPages: 1 })
  const [q, setQ] = useState('')
  const [type, setType] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [f, setF] = useState({ name: '', code: '', type: 0, countryCode: 'VN', provinceCity: '', address: '', certStandard: '' })
  const [editing, setEditing] = useState(null)
  const [selected, setSelected] = useState(null)
  const [msg, setMsg] = useState(null)

  const load = async (p = page, ps = pageSize) => {
    const r = await api.glns({ q, type, page: p, pageSize: ps })
    setData(r.data)
  }
  useEffect(() => { load(page, pageSize) }, [page, pageSize, type])

  const rows = data.items || []

  useVinaPageExport({
    title: 'Danh sách Địa điểm chuẩn GS1 (GLN-13)',
    onExportExcel: () => api.exportTableExcel({
      title: 'Danh sách Địa điểm GLN-13',
      fileName: 'MiniOrigin-GLN.xlsx',
      headers: ['Mã GLN-13', 'Tên địa điểm', 'Phân loại', 'Tỉnh/TP', 'Quốc gia', 'Chuẩn', 'Địa chỉ'],
      rows: rows.map(g => [g.code, g.name, g.type, g.provinceCity || '', g.countryCode || 'VN', g.certStandard || '', g.address || ''])
    }),
    onExportPdf: () => api.exportTablePdf({
      title: 'DANH SÁCH ĐỊA ĐIỂM CHUẨN GS1 (GLN)',
      fileName: 'MiniOrigin-GLN.pdf',
      headers: ['Mã GLN-13', 'Tên địa điểm', 'Phân loại', 'Tỉnh/TP', 'Địa chỉ'],
      rows: rows.map(g => [g.code, g.name, g.type, g.provinceCity || '—', g.address || '—'])
    })
  }, [rows])

  const add = async () => {
    try {
      if (!f.name.trim()) return
      await api.createGln({ ...f, type: Number(f.type) })
      setF({ name: '', code: '', type: 0, countryCode: 'VN', provinceCity: '', address: '', certStandard: '' })
      setMsg({ ok: true, text: 'Đã thêm địa điểm GLN.' })
      load()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const remove = async (e, id, name) => {
    e.stopPropagation()
    if (!confirm(`Xóa địa điểm ${name}?`)) return
    try {
      const r = await api.deleteGln(id)
      setMsg({ ok: true, text: r.data.msg })
      load()
    } catch (err) { setMsg({ ok: false, text: err.message }) }
  }

  return (
    <>
      <Flash msg={msg} />
      <div className="card">
        <div className="card-header"><h1 className="card-title">Đăng ký địa điểm chuẩn GS1 (GLN-13 Check Digit)</h1></div>
        <div className="form-grid" style={{ alignItems: 'flex-end' }}>
          <Field label="Tên địa điểm *"><input placeholder="VD: Kho lạnh Bình Dương" value={f.name} onChange={e => setF({ ...f, name: e.target.value })} /></Field>
          <Field label="Mã GLN-13 (để trống = tự tính Check Digit)"><input placeholder="13 chữ số GS1" value={f.code} onChange={e => setF({ ...f, code: e.target.value })} /></Field>
          <Field label="Loại"><select value={f.type} onChange={e => setF({ ...f, type: e.target.value })}>{GLNTYPES.map((t, i) => <option key={i} value={i}>{t}</option>)}</select></Field>
          <Field label="Tỉnh/TP · Quốc gia"><input placeholder="TP.HCM, VN" value={f.provinceCity} onChange={e => setF({ ...f, provinceCity: e.target.value })} /></Field>
          <Field label="Địa chỉ"><input placeholder="KCN VSIP, Bình Dương" value={f.address} onChange={e => setF({ ...f, address: e.target.value })} /></Field>
          <div><button type="button" className="btn sm" onClick={add}><Icon name="plus" size={14} /> Thêm GLN</button></div>
        </div>
      </div>

      <div className="card">
        <div className="card-header">
          <h2 className="card-title">Danh sách địa điểm GLN</h2>
        </div>

        <div className="filter-bar">
          <div className="f-item" style={{ maxWidth: 300 }}>
            <label>Tìm theo mã GLN hoặc tên địa điểm</label>
            <input value={q} onChange={e => setQ(e.target.value)} onKeyDown={e => e.key === 'Enter' && (setPage(1), load(1, pageSize))} />
          </div>
          <div className="f-item" style={{ maxWidth: 180 }}>
            <label>Loại địa điểm</label>
            <select value={type} onChange={e => { setType(e.target.value); setPage(1) }}>
              <option value="">— Tất cả —</option>
              {GLNTYPES.map((t, i) => <option key={i} value={i}>{t}</option>)}
            </select>
          </div>
          <button type="button" className="btn ghost sm" onClick={() => { setPage(1); load(1, pageSize) }}><Icon name="search" size={14} /> Lọc</button>
        </div>

        <div className="table-wrap">
          <table>
            <thead><tr><th>Mã GLN-13</th><th>Tên địa điểm</th><th>Phân loại</th><th>Khu vực</th><th>Chứng nhận</th><th>Địa chỉ</th><th className="right">Thao tác</th></tr></thead>
            <tbody>
              {rows.map(g => (
                <tr key={g.id} className="clickable" onClick={() => setSelected(g)}>
                  <td>
                    <span className="mono" style={{ fontWeight: 600 }}>{g.code}</span>
                    {g.validGs1 && <span className="pill" style={{ marginLeft: 6 }}>GS1 OK</span>}
                  </td>
                  <td><strong>{g.name}</strong></td>
                  <td><Badge text={g.type} css="primary" /></td>
                  <td className="muted">{g.provinceCity ? `${g.provinceCity} (${g.countryCode})` : g.countryCode}</td>
                  <td>{g.certStandard ? <span className="pill">{g.certStandard}</span> : '—'}</td>
                  <td className="muted cell-ellipsis" style={{ maxWidth: 200 }}>{g.address || '—'}</td>
                  <td className="right" onClick={e => e.stopPropagation()}>
                    <div className="row" style={{ justifyContent: 'flex-end', gap: 5 }}>
                      <button type="button" className="btn gray xs" title="Sửa" onClick={() => setEditing(g)}><Icon name="edit" size={12} /></button>
                      <button type="button" className="btn gray xs" title="Xóa" onClick={e => remove(e, g.id, g.name)}><Icon name="trash" size={12} /></button>
                    </div>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
        <Pager page={data.page} pageSize={pageSize} totalCount={data.totalCount} totalPages={data.totalPages}
          onPage={setPage} onPageSize={(ps) => { setPageSize(ps); setPage(1) }} />
      </div>

      {selected && (
        <Drawer title={selected.name} subtitle="Thông tin địa điểm chuẩn GS1" badge={<Badge text={selected.type} css="primary" />} onClose={() => setSelected(null)}>
          <div className="dl">
            <div className="dl-item"><span className="k">Mã GLN-13</span><span className="v mono">{selected.code}</span></div>
            <div className="dl-item"><span className="k">Phân loại</span><span className="v">{selected.type}</span></div>
            <div className="dl-item"><span className="k">Khu vực</span><span className="v">{selected.provinceCity || '—'} ({selected.countryCode})</span></div>
            <div className="dl-item"><span className="k">Tiêu chuẩn</span><span className="v">{selected.certStandard || '—'}</span></div>
            <div className="dl-item" style={{ gridColumn: '1 / -1' }}><span className="k">Địa chỉ chi tiết</span><span className="v">{selected.address || 'Chưa cập nhật'}</span></div>
          </div>
          <button type="button" className="btn ghost sm" onClick={() => navigator.clipboard?.writeText(selected.code)}>Sao chép mã GLN</button>
        </Drawer>
      )}

      {editing && (
        <Modal title={`Sửa GLN ${editing.code}`} onClose={() => setEditing(null)} footer={
          <><button type="button" className="btn gray sm" onClick={() => setEditing(null)}>Hủy</button>
            <button type="button" className="btn sm" onClick={async () => {
              try {
                await api.updateGln(editing.id, { ...editing, type: Number(editing.typeCode) })
                setEditing(null); setMsg({ ok: true, text: 'Đã cập nhật địa điểm GLN.' }); load()
              } catch (e) { setMsg({ ok: false, text: e.message }) }
            }}>Lưu</button></>
        }>
          <div className="form-grid">
            <Field label="Tên địa điểm *"><input value={editing.name} onChange={e => setEditing({ ...editing, name: e.target.value })} /></Field>
            <Field label="Mã GLN-13"><input value={editing.code} onChange={e => setEditing({ ...editing, code: e.target.value })} /></Field>
            <Field label="Loại"><select value={editing.typeCode} onChange={e => setEditing({ ...editing, typeCode: Number(e.target.value) })}>{GLNTYPES.map((t, i) => <option key={i} value={i}>{t}</option>)}</select></Field>
            <Field label="Tỉnh/TP"><input value={editing.provinceCity || ''} onChange={e => setEditing({ ...editing, provinceCity: e.target.value })} /></Field>
            <Field label="Chứng nhận"><input value={editing.certStandard || ''} onChange={e => setEditing({ ...editing, certStandard: e.target.value })} /></Field>
            <Field label="Địa chỉ"><input value={editing.address || ''} onChange={e => setEditing({ ...editing, address: e.target.value })} /></Field>
          </div>
        </Modal>
      )}
    </>
  )
}

/* ── CTE & KDE Master ─────────────────────────────────────────────────────── */
export function Ctes() {
  const [data, setData] = useState({ items: [], totalCount: 0, page: 1, pageSize: 15, totalPages: 1 })
  const [q, setQ] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [selected, setSelected] = useState(null)
  const [nf, setNf] = useState({ name: '', code: '', epcisEventType: 'ObjectEvent' })
  const [msg, setMsg] = useState(null)

  const load = async (p = page, ps = pageSize) => {
    const r = await api.ctes({ q, page: p, pageSize: ps })
    setData(r.data)
    if (selected) {
      const updated = (r.data.items || []).find(x => x.id === selected.id)
      if (updated) setSelected(updated)
    }
  }
  useEffect(() => { load(page, pageSize) }, [page, pageSize])

  const rows = data.items || []

  useVinaPageExport({
    title: 'Chuẩn Sự kiện Trọng yếu (CTE & KDE)',
    onExportExcel: () => api.exportTableExcel({
      title: 'Danh sách Chuẩn Sự kiện CTE & Trường dữ liệu KDE',
      fileName: 'MiniOrigin-CTEs.xlsx',
      headers: ['Mã CTE', 'Tên sự kiện', 'Loại EPCIS', 'Số trường KDE', 'Trường tiêu biểu'],
      rows: rows.map(c => [c.code, c.name, c.epcisEventType || 'ObjectEvent', (c.kdes || []).length, (c.kdes || []).map(k => `${k.label} (${k.key})`).join('; ') || '—'])
    }),
    onExportPdf: () => api.exportTablePdf({
      title: 'DANH SÁCH CHUẨN SỰ KIỆN TRỌNG YẾU (CTE & KDE)',
      fileName: 'MiniOrigin-CTEs.pdf',
      headers: ['Mã CTE', 'Tên sự kiện', 'Loại EPCIS', 'Số KDE', 'Trường tiêu biểu'],
      rows: rows.map(c => [c.code, c.name, c.epcisEventType || 'ObjectEvent', (c.kdes || []).length, (c.kdes || []).slice(0, 3).map(k => k.label).join(', ') || '—'])
    })
  }, [rows])

  const add = async () => {
    try {
      if (!nf.name.trim()) return
      await api.createCte({ ...nf, ordinal: (data.totalCount || 0) + 1 })
      setNf({ name: '', code: '', epcisEventType: 'ObjectEvent' })
      setMsg({ ok: true, text: 'Đã tạo loại sự kiện CTE mới.' })
      load()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const remove = async (e, c) => {
    e.stopPropagation()
    if (!confirm(`Xóa CTE ${c.name}?`)) return
    try { const r = await api.deleteCte(c.id); setMsg({ ok: true, text: r.data.msg }); load() }
    catch (err) { setMsg({ ok: false, text: err.message }) }
  }

  return (
    <>
      <Flash msg={msg} />
      <div className="card">
        <div className="card-header"><h1 className="card-title">Thêm loại sự kiện trọng yếu (CTE)</h1></div>
        <div className="row" style={{ alignItems: 'flex-end' }}>
          <Field label="Mã CTE"><input placeholder="VD: INSPECT" value={nf.code} onChange={e => setNf({ ...nf, code: e.target.value })} /></Field>
          <Field label="Tên sự kiện *"><input placeholder="VD: Kiểm định chất lượng" value={nf.name} onChange={e => setNf({ ...nf, name: e.target.value })} /></Field>
          <Field label="Loại EPCIS">
            <select value={nf.epcisEventType} onChange={e => setNf({ ...nf, epcisEventType: e.target.value })}>
              <option value="ObjectEvent">ObjectEvent</option>
              <option value="TransformationEvent">TransformationEvent</option>
              <option value="AggregationEvent">AggregationEvent</option>
            </select>
          </Field>
          <button type="button" className="btn sm" onClick={add}><Icon name="plus" size={14} /> Thêm CTE</button>
        </div>
      </div>

      <div className="card">
        <div className="card-header">
          <h2 className="card-title">Danh sách chuẩn CTE & trường dữ liệu KDE</h2>
          <div className="row">
            <input style={{ width: 220 }} placeholder="Lọc mã/tên CTE..." value={q} onChange={e => setQ(e.target.value)} onKeyDown={e => e.key === 'Enter' && (setPage(1), load(1, pageSize))} />
            <button type="button" className="btn ghost sm" onClick={() => { setPage(1); load(1, pageSize) }}><Icon name="search" size={14} /></button>
          </div>
        </div>
        <div className="table-wrap">
          <table>
            <thead><tr><th>Mã CTE</th><th>Tên sự kiện</th><th>EPCIS Type</th><th className="right">Số KDE</th><th>Trường tiêu biểu</th><th className="right">Thao tác</th></tr></thead>
            <tbody>
              {rows.map(c => (
                <tr key={c.id} className="clickable" onClick={() => setSelected(c)}>
                  <td className="mono" style={{ fontWeight: 600 }}>{c.code}</td>
                  <td><strong>{c.name}</strong></td>
                  <td><span className="pill">{c.epcisEventType || 'ObjectEvent'}</span></td>
                  <td className="right tnum">{c.kdes.length}</td>
                  <td>{c.kdes.slice(0, 3).map(k => <span key={k.id} className="pill" style={{ marginRight: 4 }}>{k.label}</span>)}</td>
                  <td className="right" onClick={e => e.stopPropagation()}>
                    <button type="button" className="btn gray xs" title="Xóa CTE" onClick={e => remove(e, c)}><Icon name="trash" size={12} /></button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
        <Pager page={data.page} pageSize={pageSize} totalCount={data.totalCount} totalPages={data.totalPages}
          onPage={setPage} onPageSize={(ps) => { setPageSize(ps); setPage(1) }} />
      </div>

      {selected && <CteDetailDrawer cte={selected} onClose={() => setSelected(null)} onChanged={() => load(page, pageSize)} />}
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
  const delKde = async (kdeId) => {
    try { await api.deleteKde(cte.id, kdeId); onChanged() }
    catch (e) { setMsg({ ok: false, text: e.message }) }
  }
  return (
    <Drawer title={cte.name} subtitle={`Mã chuẩn CTE: ${cte.code} · ${cte.epcisEventType || 'ObjectEvent'}`} badge={<span className="badge primary">{cte.kdes.length} KDE</span>} onClose={onClose}>
      <Flash msg={msg} />
      <div className="section-h" style={{ marginTop: 0 }}>Danh sách trường dữ liệu (KDE)</div>
      <div className="table-wrap" style={{ marginBottom: 18 }}>
        <table>
          <thead><tr><th>Nhãn</th><th>Key</th><th>Đơn vị</th><th>Bắt buộc</th><th></th></tr></thead>
          <tbody>
            {cte.kdes.map(k => (
              <tr key={k.id}>
                <td><strong>{k.label}</strong></td>
                <td className="mono">{k.key}</td>
                <td className="muted">{k.unit || '—'}</td>
                <td>{k.required ? <Badge text="Bắt buộc" css="warning" /> : <span className="muted">Tùy chọn</span>}</td>
                <td className="right"><button type="button" className="btn gray xs" onClick={() => delKde(k.id)}><Icon name="trash" size={11} /></button></td>
              </tr>
            ))}
            {cte.kdes.length === 0 && <tr><td colSpan={5} className="muted">Chưa có trường dữ liệu KDE.</td></tr>}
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

/* ── FTA Agreements & HS Code PSR Master ──────────────────────────────────── */
export function FtasHs() {
  const [sp, setSp] = useSearchParams()
  const initialTab = sp.get('tab') === 'hs' ? 'hs' : 'ftas'
  const [tab, setTabState] = useState(initialTab)
  const setTab = (next) => {
    setTabState(next)
    setSp({ tab: next }, { replace: true })
  }
  useEffect(() => {
    const t = sp.get('tab')
    if (t === 'ftas' || t === 'hs') setTabState(t)
  }, [sp])
  const [ftaData, setFtaData] = useState({ items: [], totalCount: 0, page: 1, pageSize: 15, totalPages: 1 })
  const [hsData, setHsData] = useState({ items: [], totalCount: 0, page: 1, pageSize: 15, totalPages: 1 })
  const [hsQ, setHsQ] = useState('')
  const [lookupFta, setLookupFta] = useState('ACFTA')
  const [lookupFob, setLookupFob] = useState(10000)
  const [lookupRes, setLookupRes] = useState([])
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [newFta, setNewFta] = useState({ code: '', name: '', coFormName: 'Form E', defaultRvcThresholdPct: 40, deMinimisPct: 10, coValidityMonths: 12, memberCountries: 'VN,CN' })
  const [newHs, setNewHs] = useState({ hsCode: '', descriptionVi: '', mfnTaxRatePct: 15, ftaTaxRatePct: 0, atigaTaxPct: 0, acftaTaxPct: 0, akftaTaxPct: 0, evftaTaxPct: 3.7, psrRule: 'RVC(40%)', rvcMinPct: 40 })
  const [msg, setMsg] = useState(null)

  const load = async (p = page, ps = pageSize) => {
    const [rf, rh, rl] = await Promise.all([
      api.ftas({ page: p, pageSize: ps }),
      api.hsCodes({ q: hsQ, page: p, pageSize: ps }),
      api.lookupHsTariff({ q: hsQ, ftaCode: lookupFta, fobValue: lookupFob })
    ])
    setFtaData(rf.data); setHsData(rh.data); setLookupRes(rl.data || [])
  }
  useEffect(() => { load(page, pageSize) }, [page, pageSize, tab, lookupFta])

  const ftaRows = ftaData.items || []
  const hsRows = hsData.items || []
  useVinaPageExport(tab === 'ftas'
    ? {
        title: 'Danh sách Hiệp định FTA & Ngưỡng RVC',
        onExportExcel: () => api.exportTableExcel({
          title: 'Danh sách Hiệp định Thương mại Tự do (FTA)',
          fileName: 'MiniOrigin-FTA.xlsx',
          headers: ['Mã FTA', 'Tên Hiệp định', 'Form C/O', 'RVC %', 'De Minimis %', 'Hiệu lực (tháng)', 'Thành viên'],
          rows: ftaRows.map(f => [f.code, f.name, f.coFormName, f.defaultRvcThresholdPct, f.deMinimisPct, f.coValidityMonths, f.memberCountries])
        }),
        onExportPdf: () => api.exportTablePdf({
          title: 'DANH SÁCH HIỆP ĐỊNH FTA & MẪU C/O',
          fileName: 'MiniOrigin-FTA.pdf',
          headers: ['Mã FTA', 'Tên Hiệp định', 'Form', 'RVC %', 'Hiệu lực', 'Thành viên'],
          rows: ftaRows.map(f => [f.code, f.name, f.coFormName, `${f.defaultRvcThresholdPct}%`, `${f.coValidityMonths} th`, f.memberCountries])
        })
      }
    : {
        title: 'Biểu thuế HS Code Đa FTA & Quy tắc PSR',
        onExportExcel: () => api.exportTableExcel({
          title: 'Biểu thuế HS Code & Hạn ngạch Thuế quan FTA',
          fileName: 'MiniOrigin-HS-Tariff.xlsx',
          headers: ['HS Code', 'Mô tả', 'MFN %', 'ATIGA %', 'ACFTA %', 'AKFTA %', 'EVFTA %', 'PSR', 'Hạn ngạch TRQ', 'Kiểm tra CN'],
          rows: hsRows.map(h => [h.hsCode, h.descriptionVi, h.mfnTaxRatePct, h.atigaTaxPct, h.acftaTaxPct, h.akftaTaxPct, h.evftaTaxPct, h.psrRule, h.hasTariffQuota ? `${h.quotaUsedTon}/${h.quotaVolumeTon}t` : 'Không', h.importControlNote || ''])
        }),
        onExportPdf: () => api.exportTablePdf({
          title: 'BIỂU THUẾ HS CODE ĐA FTA & HẠN NGẠCH',
          fileName: 'MiniOrigin-HS-Tariff.pdf',
          headers: ['HS Code', 'Mô tả', 'MFN', 'ATIGA', 'ACFTA', 'AKFTA', 'EVFTA', 'PSR'],
          rows: hsRows.map(h => [h.hsCode, h.descriptionVi, `${h.mfnTaxRatePct}%`, `${h.atigaTaxPct}%`, `${h.acftaTaxPct}%`, `${h.akftaTaxPct}%`, `${h.evftaTaxPct}%`, h.psrRule])
        })
      }, [tab, ftaRows, hsRows])

  return (
    <>
      <Flash msg={msg} />
      <div className="tabs">
        <button type="button" className={`tab-btn ${tab === 'ftas' ? 'active' : ''}`} onClick={() => { setTab('ftas'); setPage(1) }}>Hiệp định FTA & Ngưỡng RVC</button>
        <button type="button" className={`tab-btn ${tab === 'hs' ? 'active' : ''}`} onClick={() => { setTab('hs'); setPage(1) }}>Danh mục HS Code & Quy tắc PSR</button>
      </div>

      {tab === 'ftas' ? (
        <>
          <div className="card">
            <div className="card-header"><h2 className="card-title">Thêm / Cấu hình Hiệp định FTA</h2></div>
            <div className="form-grid" style={{ alignItems: 'flex-end' }}>
              <Field label="Mã FTA *"><input placeholder="VD: CPTPP" value={newFta.code} onChange={e => setNewFta({ ...newFta, code: e.target.value })} /></Field>
              <Field label="Tên Hiệp định *"><input value={newFta.name} onChange={e => setNewFta({ ...newFta, name: e.target.value })} /></Field>
              <Field label="Form C/O"><input value={newFta.coFormName} onChange={e => setNewFta({ ...newFta, coFormName: e.target.value })} /></Field>
              <Field label="RVC (%)"><input type="number" value={newFta.defaultRvcThresholdPct} onChange={e => setNewFta({ ...newFta, defaultRvcThresholdPct: Number(e.target.value) })} /></Field>
              <Field label="Nước thành viên"><input value={newFta.memberCountries} onChange={e => setNewFta({ ...newFta, memberCountries: e.target.value })} /></Field>
              <div><button type="button" className="btn sm" onClick={async () => {
                try { const r = await api.createFta(newFta); setMsg({ ok: true, text: r.data.msg }); load() }
                catch (e) { setMsg({ ok: false, text: e.message }) }
              }}><Icon name="plus" size={14} /> Thêm FTA</button></div>
            </div>
          </div>
          <div className="card">
            <div className="card-header">
              <h2 className="card-title">Danh sách Hiệp định Thương mại Tự do (FTA)</h2>
            </div>
            <div className="table-wrap">
              <table>
                <thead><tr><th>Mã FTA</th><th>Tên Hiệp định</th><th>Form C/O</th><th className="right">Ngưỡng RVC</th><th className="right">De Minimis</th><th className="right">Hiệu lực</th><th>Thành viên</th><th></th></tr></thead>
                <tbody>
                  {(ftaData.items || []).map(f => (
                    <tr key={f.id}>
                      <td className="mono" style={{ fontWeight: 700 }}>{f.code}</td>
                      <td>{f.name}</td>
                      <td><Badge text={f.coFormName} css="primary" /></td>
                      <td className="right tnum" style={{ fontWeight: 700 }}>{f.defaultRvcThresholdPct}%</td>
                      <td className="right tnum">{f.deMinimisPct}%</td>
                      <td className="right tnum">{f.coValidityMonths} tháng</td>
                      <td className="muted cell-ellipsis" style={{ maxWidth: 220 }}>{f.memberCountries}</td>
                      <td className="right"><button type="button" className="btn gray xs" onClick={async () => {
                        if (!confirm(`Xóa FTA ${f.code}?`)) return
                        await api.deleteFta(f.id); load()
                      }}><Icon name="trash" size={12} /></button></td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <Pager page={ftaData.page} pageSize={pageSize} totalCount={ftaData.totalCount} totalPages={ftaData.totalPages}
              onPage={setPage} onPageSize={(ps) => { setPageSize(ps); setPage(1) }} />
          </div>
        </>
      ) : (
        <>
          <div className="card">
            <div className="card-header"><h2 className="card-title">Thêm mã HS Code & Quy tắc xuất xứ PSR</h2></div>
            <div className="form-grid" style={{ alignItems: 'flex-end' }}>
              <Field label="HS Code *"><input placeholder="VD: 8421.23.19" value={newHs.hsCode} onChange={e => setNewHs({ ...newHs, hsCode: e.target.value })} /></Field>
              <Field label="Mô tả hàng hóa *"><input value={newHs.descriptionVi} onChange={e => setNewHs({ ...newHs, descriptionVi: e.target.value })} /></Field>
              <Field label="Thuế MFN (%)"><input type="number" value={newHs.mfnTaxRatePct} onChange={e => setNewHs({ ...newHs, mfnTaxRatePct: Number(e.target.value) })} /></Field>
              <Field label="Thuế FTA (%)"><input type="number" value={newHs.ftaTaxRatePct} onChange={e => setNewHs({ ...newHs, ftaTaxRatePct: Number(e.target.value) })} /></Field>
              <Field label="Quy tắc PSR"><input value={newHs.psrRule} onChange={e => setNewHs({ ...newHs, psrRule: e.target.value })} /></Field>
              <div><button type="button" className="btn sm" onClick={async () => {
                try { const r = await api.createHsCode(newHs); setMsg({ ok: true, text: r.data.msg }); load() }
                catch (e) { setMsg({ ok: false, text: e.message }) }
              }}><Icon name="plus" size={14} /> Thêm HS Code</button></div>
            </div>
          </div>
          <div className="card">
            <div className="card-header">
              <h2 className="card-title">Bảng mã HS Code, Biểu thuế Đa FTA & Hạn ngạch Thuế quan (TRQ)</h2>
            </div>
            <div className="filter-bar">
              <div className="f-item"><label>Tìm HS Code / Mô tả hàng</label><input placeholder="Tìm HS Code / mô tả..." value={hsQ} onChange={e => setHsQ(e.target.value)} onKeyDown={e => e.key === 'Enter' && load(1, pageSize)} /></div>
              <div className="f-item" style={{ maxWidth: 165 }}>
                <label>Tra cứu tiết kiệm theo FTA</label>
                <select value={lookupFta} onChange={e => setLookupFta(e.target.value)}>
                  <option value="ACFTA">ACFTA (Form E)</option>
                  <option value="ATIGA">ATIGA (Form D)</option>
                  <option value="AKFTA">AKFTA (Form AK)</option>
                  <option value="EVFTA">EVFTA (EUR.1)</option>
                </select>
              </div>
              <div className="f-item" style={{ maxWidth: 160 }}>
                <label>Trị giá lô mẫu FOB ($)</label>
                <input type="number" value={lookupFob} onChange={e => setLookupFob(Number(e.target.value || 10000))} />
              </div>
              <button type="button" className="btn ghost sm" onClick={() => load(1, pageSize)}><Icon name="search" size={14} /> Tra cứu</button>
            </div>
            <div className="table-wrap">
              <table>
                <thead><tr><th>HS Code</th><th>Mô tả hàng hóa</th><th className="right">MFN %</th><th className="right">ATIGA / ACFTA / AKFTA / EVFTA</th><th>Quy tắc PSR</th><th>Hạn ngạch & Chuyên ngành</th><th className="right">Tiết kiệm ({lookupFta})</th><th></th></tr></thead>
                <tbody>
                  {(hsData.items || []).map(h => {
                    const lk = lookupRes.find(x => x.id === h.id)
                    return (
                      <tr key={h.id}>
                        <td className="mono" style={{ fontWeight: 700 }}>{h.hsCode}</td>
                        <td>{h.descriptionVi}</td>
                        <td className="right tnum muted">{h.mfnTaxRatePct}%</td>
                        <td className="right tnum mono">{h.atigaTaxPct}% / {h.acftaTaxPct}% / {h.akftaTaxPct}% / {h.evftaTaxPct}%</td>
                        <td><Badge text={h.psrRule} css="primary" /></td>
                        <td>
                          {h.hasTariffQuota ? <Badge text={`TRQ ${h.quotaUsedTon}/${h.quotaVolumeTon}t (${lk?.quotaUsedPct ?? 0}%)`} css="warning" /> : <span className="muted">Không hạn ngạch</span>}
                          {h.importControlNote && <div className="muted" style={{ fontSize: 11 }}>{h.importControlNote}</div>}
                        </td>
                        <td className="right tnum" style={{ color: 'var(--ok)', fontWeight: 700 }}>{lk ? fmtUsd(lk.dutySavedUsd) : '—'}</td>
                        <td className="right"><button type="button" className="btn gray xs" onClick={async () => {
                          if (!confirm(`Xóa HS ${h.hsCode}?`)) return
                          await api.deleteHsCode(h.id); load()
                        }}><Icon name="trash" size={12} /></button></td>
                      </tr>
                    )
                  })}
                </tbody>
              </table>
            </div>
            <Pager page={hsData.page} pageSize={pageSize} totalCount={hsData.totalCount} totalPages={hsData.totalPages}
              onPage={setPage} onPageSize={(ps) => { setPageSize(ps); setPage(1) }} />
          </div>
        </>
      )}
    </>
  )
}

/* ── Multi-Tenant Organizations Master ────────────────────────────────────── */
export function Orgs({ onSwitched }) {
  const [data, setData] = useState({ items: [], totalCount: 0, page: 1, pageSize: 15, totalPages: 1 })
  const [q, setQ] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const EMPTY_ORG = { code: '', name: '', taxCode: '', exporterRegNo: '', defaultCurrency: 'USD', address: '', legalRepresentative: '', phone: '', email: '' }
  const [f, setF] = useState(EMPTY_ORG)
  const [msg, setMsg] = useState(null)
  const [detail, setDetail] = useState(null) // { id, ...fields, isActive, apiKeyMasked } — modal chi tiết/sửa
  const [saving, setSaving] = useState(false)
  const NA = <span className="muted" style={{ fontStyle: 'italic' }}>Chưa khai báo</span>

  const load = async (p = page, ps = pageSize) => {
    const r = await api.orgs({ q, page: p, pageSize: ps })
    setData(r.data)
  }

  const saveDetail = async () => {
    if (!detail?.name?.trim()) { setMsg({ ok: false, text: 'Cần nhập tên doanh nghiệp.' }); return }
    setSaving(true)
    try {
      const { id, apiKeyMasked, current, createdAt, ...body } = detail
      const r = await api.updateOrg(id, body)
      setMsg({ ok: true, text: r.data?.msg || 'Đã cập nhật tổ chức.' })
      setDetail(null); await load(); onSwitched?.()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
    finally { setSaving(false) }
  }

  const rotateKey = async (o) => {
    if (!confirm(`Xoay API Key của "${o.name}"?\nKey cũ sẽ vô hiệu hóa NGAY LẬP TỨC; các hệ thống đang dùng key cũ sẽ ngừng hoạt động.`)) return
    try {
      const r = await api.rotateOrgKey(o.id)
      setMsg({ ok: true, text: `API Key mới: ${r.data.apiKeyMasked}` }); load()
    } catch (e) { setMsg({ ok: false, text: `Xoay Key thất bại: ${e.message}` }) }
  }
  useEffect(() => { load(page, pageSize) }, [page, pageSize])

  const orgRows = data.items || []
  // Cột thống nhất cho Excel và PDF; không xuất API Key.
  const orgExportHeaders = ['Mã tổ chức', 'Tên doanh nghiệp', 'Mã số thuế', 'Mã Exporter ECOSYS', 'Trạng thái', 'Đang chọn']
  const orgExportRows = orgRows.map(o => [o.code || 'DEFAULT', o.name, o.taxCode || 'Chưa khai báo', o.exporterRegNo || 'Chưa khai báo', o.isActive ? 'Hoạt động' : 'Tạm khóa', o.current ? 'Đang chọn' : ''])
  useVinaPageExport({
    title: 'Quản trị Tổ chức',
    onExportExcel: () => api.exportTableExcel({
      title: 'Danh sách Tổ chức Xuất khẩu',
      fileName: 'MiniOrigin-ToChuc.xlsx',
      headers: orgExportHeaders,
      rows: orgExportRows
    }),
    onExportPdf: () => api.exportTablePdf({
      title: 'DANH SÁCH PHÁP NHÂN / TỔ CHỨC XUẤT KHẨU',
      fileName: 'MiniOrigin-ToChuc.pdf',
      headers: orgExportHeaders,
      rows: orgExportRows
    })
  }, [orgRows])

  const switchTo = async (id) => {
    try {
      const r = await api.switchOrg(id)
      setMsg({ ok: true, text: r.data.msg })
      await load()
      onSwitched?.()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  return (
    <>
      <Flash msg={msg} />
      <div className="card">
        <div className="card-header"><h1 className="card-title">Thêm Pháp nhân / Tổ chức Xuất khẩu</h1></div>
        <div className="form-grid" style={{ alignItems: 'flex-end' }}>
          <Field label="Mã Org"><input placeholder="VD: ORG-XNK-HN" value={f.code} onChange={e => setF({ ...f, code: e.target.value })} /></Field>
          <Field label="Tên doanh nghiệp *"><input placeholder="VD: Công ty TNHH Nông sản Sạch" value={f.name} onChange={e => setF({ ...f, name: e.target.value })} /></Field>
          <Field label="Mã số thuế"><input value={f.taxCode} onChange={e => setF({ ...f, taxCode: e.target.value })} /></Field>
          <Field label="Mã Exporter ECOSYS"><input value={f.exporterRegNo} onChange={e => setF({ ...f, exporterRegNo: e.target.value })} /></Field>
          <Field label="Địa chỉ trụ sở"><input value={f.address} onChange={e => setF({ ...f, address: e.target.value })} /></Field>
          <Field label="Người đại diện pháp luật"><input value={f.legalRepresentative} onChange={e => setF({ ...f, legalRepresentative: e.target.value })} /></Field>
          <Field label="Điện thoại"><input value={f.phone} onChange={e => setF({ ...f, phone: e.target.value })} /></Field>
          <Field label="Email"><input type="email" value={f.email} onChange={e => setF({ ...f, email: e.target.value })} /></Field>
          <Field label="Tiền tệ mặc định"><input value={f.defaultCurrency} onChange={e => setF({ ...f, defaultCurrency: e.target.value.toUpperCase() })} maxLength={3} /></Field>
          <div><button type="button" className="btn sm" onClick={async () => {
            try {
              const r = await api.createOrg(f)
              setF(EMPTY_ORG)
              setMsg({ ok: true, text: r.data.msg }); load(); onSwitched?.()
            } catch (e) { setMsg({ ok: false, text: e.message }) }
          }}><Icon name="plus" size={14} /> Tạo tổ chức</button></div>
        </div>
      </div>

      <div className="card">
        <div className="card-header">
          <h2 className="card-title">Danh sách Tổ chức & Chuyển đổi tổ chức</h2>
          <div className="row">
            <input style={{ width: 220 }} placeholder="Tìm tên/mã tổ chức..." value={q} onChange={e => setQ(e.target.value)} onKeyDown={e => e.key === 'Enter' && load(1, pageSize)} />
            <button type="button" className="btn ghost sm" onClick={() => load(1, pageSize)}><Icon name="search" size={14} /></button>
          </div>
        </div>
        <div className="table-wrap">
          <table>
            <thead><tr><th>Mã Org</th><th>Tên doanh nghiệp</th><th>MST / ECOSYS</th><th>API Key (Masked)</th><th>Trạng thái</th><th className="right">Thao tác</th></tr></thead>
            <tbody>
              {(data.items || []).map(o => (
                <tr key={o.id} onDoubleClick={(e) => { if (e.target.closest('button')) return; setDetail({ ...o }) }} style={{ cursor: 'pointer' }} title="Nhấp đúp để xem chi tiết / chỉnh sửa">
                  <td className="mono" style={{ fontWeight: 700 }}>{o.code || 'DEFAULT'}</td>
                  <td><strong>{o.name}</strong> {o.current && <Badge text="Đang hoạt động" css="success" />}</td>
                  <td className="mono muted">
                    {(o.taxCode || o.exporterRegNo)
                      ? <>{o.taxCode || NA} · {o.exporterRegNo || NA}</>
                      : <>{NA} <button type="button" className="btn ghost xs" onClick={() => setDetail({ ...o })}>Nhập nhanh</button></>}
                  </td>
                  <td className="mono muted">{o.apiKeyMasked || <>{NA} <button type="button" className="btn ghost xs" onClick={() => rotateKey(o)}>Tạo Key</button></>}</td>
                  <td><Badge text={o.isActive ? 'Hoạt động' : 'Tạm khóa'} css={o.isActive ? 'primary' : 'secondary'} /></td>
                  <td className="right">
                    <div className="row" style={{ justifyContent: 'flex-end', gap: 5 }}>
                      {!o.current && <button type="button" className="btn sm" onClick={() => switchTo(o.id)}>Chuyển sang Org này</button>}
                      <button type="button" className="btn ghost xs" onClick={() => setDetail({ ...o })}>Sửa</button>
                      <button type="button" className="btn ghost xs" onClick={() => rotateKey(o)}>Xoay Key</button>
                      <button type="button" className="btn gray xs" onClick={async () => {
                        if (!confirm(`Xóa tổ chức ${o.name}?`)) return
                        try { const r = await api.deleteOrg(o.id); setMsg({ ok: true, text: r.data.msg }); load(); onSwitched?.() }
                        catch (e) { setMsg({ ok: false, text: e.message }) }
                      }}><Icon name="trash" size={12} /></button>
                    </div>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
        <Pager page={data.page} pageSize={pageSize} totalCount={data.totalCount} totalPages={data.totalPages}
          onPage={setPage} onPageSize={(ps) => { setPageSize(ps); setPage(1) }} />
      </div>

      {detail && (
        <div role="dialog" aria-modal="true" aria-label="Chi tiết tổ chức" onClick={() => setDetail(null)}
          style={{ position: 'fixed', inset: 0, zIndex: 1400, background: 'rgba(15,23,42,.5)', display: 'flex', alignItems: 'center', justifyContent: 'center', padding: 16 }}>
          <div className="card" onClick={e => e.stopPropagation()} style={{ width: '100%', maxWidth: 640, maxHeight: '88vh', overflowY: 'auto', marginBottom: 0 }}>
            <div className="card-header">
              <h2 className="card-title">Chi tiết tổ chức · {detail.code || 'DEFAULT'}</h2>
              <button type="button" className="btn ghost sm" onClick={() => setDetail(null)}>Đóng</button>
            </div>
            <div className="form-grid">
              <Field label="Mã Org"><input value={detail.code || ''} onChange={e => setDetail({ ...detail, code: e.target.value })} /></Field>
              <Field label="Tên doanh nghiệp *"><input value={detail.name || ''} onChange={e => setDetail({ ...detail, name: e.target.value })} /></Field>
              <Field label="Mã số thuế"><input value={detail.taxCode || ''} onChange={e => setDetail({ ...detail, taxCode: e.target.value })} /></Field>
              <Field label="Mã Exporter ECOSYS"><input value={detail.exporterRegNo || ''} onChange={e => setDetail({ ...detail, exporterRegNo: e.target.value })} /></Field>
              <Field label="Địa chỉ trụ sở"><input value={detail.address || ''} onChange={e => setDetail({ ...detail, address: e.target.value })} /></Field>
              <Field label="Người đại diện pháp luật"><input value={detail.legalRepresentative || ''} onChange={e => setDetail({ ...detail, legalRepresentative: e.target.value })} /></Field>
              <Field label="Điện thoại"><input value={detail.phone || ''} onChange={e => setDetail({ ...detail, phone: e.target.value })} /></Field>
              <Field label="Email"><input type="email" value={detail.email || ''} onChange={e => setDetail({ ...detail, email: e.target.value })} /></Field>
              <Field label="Tiền tệ mặc định"><input maxLength={3} value={detail.defaultCurrency || ''} onChange={e => setDetail({ ...detail, defaultCurrency: e.target.value.toUpperCase() })} /></Field>
              <Field label="Trạng thái">
                <select value={detail.isActive ? '1' : '0'} onChange={e => setDetail({ ...detail, isActive: e.target.value === '1' })}>
                  <option value="1">Hoạt động</option><option value="0">Tạm khóa</option>
                </select>
              </Field>
              <Field label="API Key (đã che)"><input readOnly value={detail.apiKeyMasked || 'Chưa khai báo'} /></Field>
            </div>
            <div className="row" style={{ justifyContent: 'flex-end', gap: 8, marginTop: 12 }}>
              <button type="button" className="btn ghost sm" onClick={() => setDetail(null)}>Hủy</button>
              <button type="button" className="btn sm" disabled={saving} onClick={saveDetail}>{saving ? 'Đang lưu...' : 'Lưu thay đổi'}</button>
            </div>
          </div>
        </div>
      )}
    </>
  )
}

/* ── Public Trace & Genealogy ─────────────────────────────────────────────── */
function TraceNode({ t, level = 0 }) {
  return (
    <div style={{ marginLeft: level * 20, borderLeft: level ? '2px solid var(--brand-border)' : 'none', paddingLeft: level ? 14 : 0 }}>
      <div className="card" style={{ marginBottom: 12 }}>
        <div className="row" style={{ justifyContent: 'space-between', marginBottom: 10 }}>
          <div className="row" style={{ gap: 8 }}>
            <strong style={{ fontSize: 15 }}>{t.product}</strong>
            <span className="badge primary mono">{t.code}</span>
            {t.hsCode && <span className="pill mono">HS {t.hsCode}</span>}
            <span className="pill">{t.status}</span>
            {t.recalled && <Badge text="THU HỒI" css="danger" />}
          </div>
          {t.origin && <span className="muted">Xuất xứ: {t.origin}</span>}
        </div>
        <div className="timeline">
          {t.events.map((e, i) => (
            <div key={i} className="tl-item">
              <div className="tl-dot" />
              <div>
                <strong>{e.cte}</strong> {e.bizStep && <span className="badge info">{e.bizStep}</span>} {e.gln ? <span className="muted">@ {e.gln}</span> : ''} <span className="muted tnum" style={{ fontSize: 11.5 }}>{fmtDateTime(e.when)}</span>
              </div>
              {e.hash && <div className="mono muted" style={{ fontSize: 10.5 }}>SHA-256: {e.hash.slice(0, 18)}…</div>}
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

export function Trace() {
  const { code: routeCode } = useParams()
  const [searchParams] = useSearchParams()
  const initial = routeCode || searchParams.get('code') || 'GAO-ST25-2026-A'
  const [code, setCode] = useState(initial)
  const [lots, setLots] = useState([])
  const [res, setRes] = useState(null)
  const [err, setErr] = useState(null)
  const [flash, setFlash] = useState(null)

  const loadLots = () => api.lots().then(r => setLots(r.data?.items || r.data || [])).catch(() => {})

  const doTrace = async (targetCode) => {
    const c = (targetCode ?? code).trim()
    if (!c) return
    try { const r = await api.trace(c); setRes(r.data); setErr(null) }
    catch (e) { setErr(e.message); setRes(null) }
  }

  useEffect(() => { loadLots() }, [])

  useEffect(() => {
    const c = routeCode || searchParams.get('code') || 'GAO-ST25-2026-A'
    setCode(c)
    doTrace(c)
  }, [routeCode, searchParams])

  const activeLot = lots.find(l => l.code === res?.code)

  const flattenTraceRows = (root) => {
    if (!root) return []
    const out = []
    const walk = (node, level) => {
      const prefix = level === 0 ? 'Thành phẩm' : `NVL cấp ${level}`
      if (node.events && node.events.length > 0) {
        node.events.forEach(e => {
          out.push([
            node.code,
            node.product,
            prefix,
            node.hsCode || '—',
            node.recalled ? 'THU HỒI' : node.status,
            e.cte,
            e.bizStep || '—',
            e.gln || node.origin || '—',
            fmtDateTime(e.when),
            e.hash || '—'
          ])
        })
      } else {
        out.push([
          node.code,
          node.product,
          prefix,
          node.hsCode || '—',
          node.recalled ? 'THU HỒI' : node.status,
          'Chưa có sự kiện',
          '—',
          node.origin || '—',
          '—',
          '—'
        ])
      }
      ;(node.parents || []).forEach(p => walk(p, level + 1))
    }
    walk(root, 0)
    return out
  }

  useVinaPageExport({
    title: res ? `Truy hồi Phả hệ Lô ${res.code}` : 'Truy hồi Xuôi/Ngược & Khóa Lô Recall',
    onExportExcel: res
      ? () => api.exportTableExcel({
          title: `Truy hồi Phả hệ Lô ${res.code} (${res.product})`,
          fileName: `MiniOrigin-Trace-${res.code}.xlsx`,
          headers: ['Mã lô', 'Sản phẩm', 'Cấp phả hệ', 'HS Code', 'Trạng thái', 'Sự kiện CTE', 'BizStep', 'Địa điểm GLN', 'Thời gian', 'SHA-256 Hash'],
          rows: flattenTraceRows(res)
        })
      : null,
    onExportPdf: activeLot
      ? () => api.exportLotCertificatePdf(activeLot.id)
      : res
        ? () => api.exportTablePdf({
            title: `TRUY HỒI PHẢ HỆ NGUỒN GỐC — ${res.code}`,
            fileName: `MiniOrigin-Trace-${res.code}.pdf`,
            headers: ['Mã lô', 'Sản phẩm', 'Cấp', 'Sự kiện', 'Địa điểm GLN', 'Thời gian'],
            rows: flattenTraceRows(res).map(r => [r[0], r[1], r[2], r[5], r[7], r[8]])
          })
        : null
  }, [res, activeLot])

  const toggleRecall = async (lock) => {
    if (!activeLot) return
    try {
      const r = await api.setLotStatus(activeLot.id, lock ? 3 : 1)
      setFlash({ ok: true, text: lock ? `Đã khóa lô ${activeLot.code} ở trạng thái THU HỒI (Recall Lock).` : `Đã mở khóa lô ${activeLot.code}.` })
      await Promise.all([loadLots(), doTrace(activeLot.code)])
    } catch (e) {
      setFlash({ ok: false, text: e.message })
    }
  }

  return (
    <>
      <Flash msg={flash} />
      <div className="card">
        <div className="card-header">
          <div>
            <h1 className="card-title">Truy hồi Xuôi/Ngược, Phả hệ GS1 & Khóa Lô Recall (QA/QC)</h1>
            <div className="muted">Quét mã lô để truy hồi nguyên liệu đầu vào (Backward), chuỗi sự kiện EPCIS & khóa lô thu hồi tức thời</div>
          </div>
          {activeLot && (
            <div className="row" style={{ gap: 8 }}>
              {activeLot.status !== 3 ? (
                <button type="button" className="btn danger sm" onClick={() => toggleRecall(true)}>
                  <Icon name="shield" size={14} /> Khóa Lô Thu hồi (Recall Lock)
                </button>
              ) : (
                <button type="button" className="btn ghost sm" onClick={() => toggleRecall(false)}>
                  Mở khóa Lô Thu hồi
                </button>
              )}
            </div>
          )}
        </div>
        <div className="form-grid" style={{ alignItems: 'flex-end' }}>
          <Field label="Chọn nhanh từ danh sách Lô sản xuất">
            <select value={code} onChange={e => { setCode(e.target.value); if (e.target.value) doTrace(e.target.value) }}>
              <option value="">— Chọn lô sản xuất —</option>
              {lots.map(l => (
                <option key={l.id} value={l.code}>
                  {l.code} — {l.productName} ({l.statusText})
                </option>
              ))}
            </select>
          </Field>
          <Field label="Hoặc nhập mã lô / quét QR">
            <input value={code} onChange={e => setCode(e.target.value)} onKeyDown={e => e.key === 'Enter' && doTrace()} placeholder="VD: GAO-ST25-2026-A, HUB-USBC-2604" />
          </Field>
          <div>
            <button type="button" className="btn sm" onClick={() => doTrace()}><Icon name="search" size={14} /> Truy hồi Xuôi/Ngược</button>
          </div>
        </div>
      </div>
      {err && <Flash msg={{ ok: false, text: err }} />}
      {res && res.recalled && (
        <div className="flash err">CẢNH BÁO THU HỒI SẢN PHẨM: {res.recallReason || 'Lô hàng hoặc nguyên liệu nguồn đã bị thu hồi.'}</div>
      )}
      {res && (
        <div className="card" style={{ background: 'var(--brand-soft)', borderColor: 'var(--brand-border)' }}>
          <div className="row" style={{ justifyContent: 'space-between', alignItems: 'center' }}>
            <div>
              <div className="muted" style={{ color: 'var(--brand)', fontWeight: 700, fontSize: 11.5, textTransform: 'uppercase' }}>Chứng nhận truy xuất nguồn gốc GS1</div>
              <h2 style={{ margin: '4px 0' }}>{res.product} — <span className="mono">{res.code}</span></h2>
              <div className="muted">Xuất xứ gốc: {res.origin || 'Theo chuỗi sự kiện'} {res.hsCode ? `· HS Code ${res.hsCode}` : ''} · Phả hệ gồm {res.parents.length} lô nguyên liệu</div>
            </div>
            <QrImg text={`${window.location.origin}/trace/${encodeURIComponent(res.code)}`} size={88} />
          </div>
        </div>
      )}
      {res && <TraceNode t={res} />}
    </>
  )
}
