import React, { useEffect, useState } from 'react'
import { useNavigate, useSearchParams } from 'react-router-dom'
import { api, fmtDate, fmtNum, LOTSTATUSES } from '../api'
import { Icon, Badge, Flash, Pager } from '../components/Ui'
import { useVinaPageExport } from '../vinacore-ui/index.js'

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
