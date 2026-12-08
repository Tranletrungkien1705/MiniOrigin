import React, { useEffect, useState } from 'react'
import { api, fmtDate, fmtUsd } from '../api'
import { Icon, Badge, Flash, Field, Modal, Pager } from '../components/Ui'

export function CustomsPage() {
  const [data, setData] = useState({ items: [], totalCount: 0, page: 1, pageSize: 15, totalPages: 1 })
  const [allRows, setAllRows] = useState([])
  const [cos, setCos] = useState([])
  const [q, setQ] = useState('')
  const [channel, setChannel] = useState('')
  const [debtStatus, setDebtStatus] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [editing, setEditing] = useState(null)
  const [clearing, setClearing] = useState(null)
  const [clearCoNo, setClearCoNo] = useState('')
  const [clearCoId, setClearCoId] = useState('')
  const [msg, setMsg] = useState(null)

  const load = async (p = page, ps = pageSize) => {
    const [pg, full, rco] = await Promise.all([
      api.customs({ q, channel, debtStatus, page: p, pageSize: ps }),
      api.customs(),
      api.cos()
    ])
    setData(pg.data)
    setAllRows(full.data || [])
    setCos(rco.data || [])
  }
  useEffect(() => { load(page, pageSize) }, [page, pageSize, channel, debtStatus])

  const rows = data.items || []
  const greenCnt = allRows.filter(x => x.channelColor === 'Green').length
  const yellowCnt = allRows.filter(x => x.channelColor === 'Yellow').length
  const redCnt = allRows.filter(x => x.channelColor === 'Red').length
  const debtCnt = allRows.filter(x => x.coDebtStatus !== 'Cleared').length
  const exposureUsd = allRows.filter(x => x.coDebtStatus !== 'Cleared').reduce((s, x) => s + Number(x.dutySavedUsd || 0), 0)

  const channelBadge = (c) => c === 'Green' ? <Badge text="Luồng Xanh" css="success" /> : c === 'Yellow' ? <Badge text="Luồng Vàng" css="warning" /> : <Badge text="Luồng Đỏ" css="danger" />
  const debtBadge = (d) => {
    if (d.coDebtStatus === 'Cleared') return <Badge text="Đã nộp đủ C/O" css="success" />
    if (d.coDebtStatus === 'Overdue') return <Badge text={`Quá hạn (${Math.abs(d.daysRemaining || 0)}d)`} css="danger" />
    return <Badge text={`Nợ C/O (còn ${Math.max(0, d.daysRemaining || 0)}d)`} css="warning" />
  }

  const submitClear = async () => {
    try {
      const r = await api.clearCustomsCoDebt(clearing.id, { coNumber: clearCoNo, coCertificateId: clearCoId ? Number(clearCoId) : null })
      setMsg({ ok: true, text: r.data.msg })
      setClearing(null)
      load()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const remove = async (e, id, declNo) => {
    e.stopPropagation()
    if (!confirm(`Xóa tờ khai hải quan ${declNo}?`)) return
    try {
      const r = await api.deleteCustoms(id)
      setMsg({ ok: true, text: r.data.msg })
      load()
    } catch (err) { setMsg({ ok: false, text: err.message }) }
  }

  return (
    <>
      <Flash msg={msg} />
      <div className="kpi-grid">
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Tổng tờ khai VNACCS</span><div className="kpi-icon"><Icon name="shield" size={17} /></div></div>
          <div className="kpi-val">{allRows.length}</div>
          <div className="kpi-sub"><span>Xanh: {greenCnt} · Vàng: {yellowCnt} · Đỏ: {redCnt}</span></div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Tỷ lệ Luồng Xanh</span><div className="kpi-icon"><Icon name="activity" size={17} /></div></div>
          <div className="kpi-val" style={{ color: 'var(--ok)' }}>{allRows.length ? Math.round(greenCnt * 100 / allRows.length) : 0}%</div>
          <div className="kpi-sub"><span>Miễn kiểm tra hồ sơ C/O giấy</span></div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Tờ khai Đang Nợ C/O (30d)</span><div className="kpi-icon"><Icon name="cert" size={17} /></div></div>
          <div className="kpi-val" style={{ color: debtCnt > 0 ? 'var(--warn)' : 'var(--ok)' }}>{debtCnt}</div>
          <div className="kpi-sub"><span>Nguy cơ truy thu MFN: {fmtUsd(exposureUsd)}</span></div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Thuế FTA Đã Quyết toán</span><div className="kpi-icon"><Icon name="bar" size={17} /></div></div>
          <div className="kpi-val" style={{ color: 'var(--ok)' }}>
            {fmtUsd(allRows.filter(x => x.coDebtStatus === 'Cleared').reduce((s, x) => s + Number(x.dutySavedUsd || 0), 0))}
          </div>
          <div className="kpi-sub"><span>Đã đối chiếu hoàn tất VNACCS</span></div>
        </div>
      </div>

      <div className="card">
        <div className="card-header">
          <div>
            <h1 className="card-title">Quản lý Tờ khai Hải quan VNACCS & Theo dõi Nợ C/O (30 ngày)</h1>
            <div className="muted">Theo dõi phân luồng Xanh/Vàng/Đỏ, thời hạn nộp bổ sung C/O theo TT 33/2023/TT-BTC & rủi ro truy thu thuế MFN</div>
          </div>
          <div className="row" style={{ gap: 8 }}>
            <button type="button" className="btn ghost sm" onClick={() => api.exportTableExcel({
              title: 'Danh sach To khai Hai quan VNACCS',
              fileName: 'MiniOrigin-Customs-VNACCS.xlsx',
              headers: ['Số tờ khai', 'Cửa khẩu / Cảng', 'Luồng', 'HS Code', 'Hàng hóa', 'Số C/O', 'FOB ($)', 'Thuế MFN ($)', 'Thuế FTA ($)', 'Tiết kiệm ($)', 'Nợ C/O', 'Hạn chót'],
              rows: rows.map(d => [d.declNo, d.portName, d.channelColor, d.hsCode, d.productSummary, d.coNumber || '', d.fobValueUsd, d.mfnDutyUsd, d.ftaDutyUsd, d.dutySavedUsd, d.coDebtStatus, fmtDate(d.coDueDate)])
            }).catch(e => setMsg({ ok: false, text: e.message }))}><Icon name="file" size={14} /> Xuất Excel (.xlsx)</button>
            <button type="button" className="btn ghost sm" onClick={() => api.exportTablePdf({
              title: 'THEO DÕI TỜ KHAI HẢI QUAN VNACCS & NỢ C/O',
              fileName: 'MiniOrigin-Customs-VNACCS.pdf',
              headers: ['Số tờ khai', 'Cửa khẩu', 'Luồng', 'HS Code', 'Số C/O', 'FOB ($)', 'Tiết kiệm ($)', 'Tình trạng C/O'],
              rows: rows.map(d => [d.declNo, d.portName, d.channelColor, d.hsCode, d.coNumber || '—', fmtUsd(d.fobValueUsd), fmtUsd(d.dutySavedUsd), d.coDebtStatus])
            }).catch(e => setMsg({ ok: false, text: e.message }))}><Icon name="printer" size={14} /> In / Tải PDF</button>
            <button type="button" className="btn sm" onClick={() => setEditing({ id: null, declNo: '', portName: 'Cảng Cát Lái — Terminal B', channelColor: 'Yellow', coCertificateId: '', coNumber: '', hsCode: '9405.21.90', productSummary: '', fobValueUsd: 15000, mfnDutyUsd: 2250, ftaDutyUsd: 0, dutySavedUsd: 2250, coDebtStatus: 'PendingCO', notes: '' })}>
              <Icon name="plus" size={14} /> Thêm tờ khai VNACCS
            </button>
          </div>
        </div>

        <div className="filter-bar">
          <div className="f-item">
            <label>Tìm theo Số tờ khai, Cửa khẩu, C/O, HS Code</label>
            <input placeholder="VD: 106884, Cát Lái, Form E..." value={q} onChange={e => setQ(e.target.value)} onKeyDown={e => e.key === 'Enter' && (setPage(1), load(1, pageSize))} />
          </div>
          <div className="f-item" style={{ maxWidth: 165 }}>
            <label>Phân luồng VNACCS</label>
            <select value={channel} onChange={e => { setChannel(e.target.value); setPage(1) }}>
              <option value="">— Tất cả luồng —</option>
              <option value="Green">Luồng Xanh</option>
              <option value="Yellow">Luồng Vàng</option>
              <option value="Red">Luồng Đỏ</option>
            </select>
          </div>
          <div className="f-item" style={{ maxWidth: 180 }}>
            <label>Tình trạng nợ C/O</label>
            <select value={debtStatus} onChange={e => { setDebtStatus(e.target.value); setPage(1) }}>
              <option value="">— Tất cả —</option>
              <option value="Cleared">Đã nộp đủ C/O</option>
              <option value="PendingCO">Đang nợ C/O (30 ngày)</option>
              <option value="Overdue">Quá hạn nợ C/O</option>
            </select>
          </div>
          <button type="button" className="btn ghost sm" onClick={() => { setPage(1); load(1, pageSize) }}><Icon name="search" size={14} /> Lọc</button>
        </div>

        <div className="table-wrap">
          <table>
            <thead>
              <tr>
                <th>Số tờ khai</th>
                <th>Cửa khẩu / Cảng</th>
                <th>Luồng</th>
                <th>HS Code · Hàng hóa</th>
                <th>Số C/O</th>
                <th className="right">FOB ($)</th>
                <th className="right">Tiết kiệm FTA</th>
                <th>Trạng thái Nợ C/O</th>
                <th className="right">Thao tác</th>
              </tr>
            </thead>
            <tbody>
              {rows.map(d => (
                <tr key={d.id} className="clickable" onClick={() => setEditing({ ...d })}>
                  <td>
                    <div className="mono" style={{ fontWeight: 700 }}>{d.declNo}</div>
                    <div className="muted tnum" style={{ fontSize: 11 }}>{fmtDate(d.registeredAt)}</div>
                  </td>
                  <td>{d.portName}</td>
                  <td>{channelBadge(d.channelColor)}</td>
                  <td>
                    <span className="mono" style={{ fontWeight: 600 }}>{d.hsCode}</span>
                    <div className="muted cell-ellipsis" style={{ maxWidth: 210 }}>{d.productSummary}</div>
                  </td>
                  <td className="mono">{d.coNumber || '—'}</td>
                  <td className="right tnum">{fmtUsd(d.fobValueUsd)}</td>
                  <td className="right tnum" style={{ color: 'var(--ok)', fontWeight: 700 }}>{fmtUsd(d.dutySavedUsd)}</td>
                  <td>{debtBadge(d)}</td>
                  <td className="right" onClick={e => e.stopPropagation()}>
                    <div className="row" style={{ justifyContent: 'flex-end', gap: 5 }}>
                      {d.coDebtStatus !== 'Cleared' && (
                        <button type="button" className="btn success xs" onClick={() => { setClearing(d); setClearCoNo(d.coNumber || ''); setClearCoId(d.coCertificateId || '') }}>
                          Trả nợ C/O
                        </button>
                      )}
                      <button type="button" className="btn gray xs" title="Xóa" onClick={e => remove(e, d.id, d.declNo)}><Icon name="trash" size={12} /></button>
                    </div>
                  </td>
                </tr>
              ))}
              {rows.length === 0 && <tr><td colSpan={9} className="muted" style={{ padding: 20 }}>Chưa có tờ khai hải quan phù hợp.</td></tr>}
            </tbody>
          </table>
        </div>
        <Pager page={data.page} pageSize={pageSize} totalCount={data.totalCount} totalPages={data.totalPages}
          onPage={setPage} onPageSize={ps => { setPageSize(ps); setPage(1) }} />
      </div>

      {editing && (
        <Modal title={editing.id ? `Sửa tờ khai ${editing.declNo}` : 'Đăng ký Tờ khai Hải quan VNACCS mới'} onClose={() => setEditing(null)}
          footer={
            <>
              <button type="button" className="btn gray sm" onClick={() => setEditing(null)}>Hủy</button>
              <button type="button" className="btn sm" onClick={async () => {
                try {
                  const payload = {
                    ...editing,
                    coCertificateId: editing.coCertificateId ? Number(editing.coCertificateId) : null,
                    fobValueUsd: Number(editing.fobValueUsd || 0),
                    mfnDutyUsd: Number(editing.mfnDutyUsd || 0),
                    ftaDutyUsd: Number(editing.ftaDutyUsd || 0),
                    dutySavedUsd: Number(editing.dutySavedUsd || 0)
                  }
                  const r = editing.id ? await api.updateCustoms(editing.id, payload) : await api.createCustoms(payload)
                  setEditing(null); setMsg({ ok: true, text: r.data.msg }); load()
                } catch (e) { setMsg({ ok: false, text: e.message }) }
              }}>Lưu tờ khai</button>
            </>
          }>
          <div className="form-grid">
            <Field label="Số tờ khai VNACCS *"><input className="mono" value={editing.declNo} onChange={e => setEditing({ ...editing, declNo: e.target.value })} placeholder="VD: 106955001122" /></Field>
            <Field label="Cửa khẩu / Cảng"><input value={editing.portName} onChange={e => setEditing({ ...editing, portName: e.target.value })} /></Field>
            <Field label="Luồng VNACCS">
              <select value={editing.channelColor} onChange={e => setEditing({ ...editing, channelColor: e.target.value })}>
                <option value="Green">Luồng Xanh (Miễn kiểm)</option>
                <option value="Yellow">Luồng Vàng (Kiểm hồ sơ)</option>
                <option value="Red">Luồng Đỏ (Kiểm hóa)</option>
              </select>
            </Field>
            <Field label="Tình trạng Nợ C/O">
              <select value={editing.coDebtStatus} onChange={e => setEditing({ ...editing, coDebtStatus: e.target.value })}>
                <option value="Cleared">Đã nộp đủ C/O</option>
                <option value="PendingCO">Nợ C/O (hạn 30 ngày)</option>
                <option value="Overdue">Quá hạn C/O</option>
              </select>
            </Field>
            <Field label="Hồ sơ C/O liên kết">
              <select value={editing.coCertificateId || ''} onChange={e => {
                const c = cos.find(x => x.id === Number(e.target.value))
                setEditing({ ...editing, coCertificateId: e.target.value, coNumber: c ? c.coNumber : editing.coNumber })
              }}>
                <option value="">— Chọn C/O hoặc nhập tay —</option>
                {cos.map(c => <option key={c.id} value={c.id}>{c.coNumber} ({c.formType})</option>)}
              </select>
            </Field>
            <Field label="Số C/O"><input className="mono" value={editing.coNumber || ''} onChange={e => setEditing({ ...editing, coNumber: e.target.value })} /></Field>
            <Field label="Mã HS Code"><input className="mono" value={editing.hsCode} onChange={e => setEditing({ ...editing, hsCode: e.target.value })} /></Field>
            <Field label="FOB (USD)"><input type="number" value={editing.fobValueUsd} onChange={e => setEditing({ ...editing, fobValueUsd: e.target.value })} /></Field>
            <Field label="Thuế MFN (USD)"><input type="number" value={editing.mfnDutyUsd} onChange={e => setEditing({ ...editing, mfnDutyUsd: e.target.value })} /></Field>
            <Field label="Thuế FTA (USD)"><input type="number" value={editing.ftaDutyUsd} onChange={e => setEditing({ ...editing, ftaDutyUsd: e.target.value })} /></Field>
          </div>
          <div style={{ marginTop: 10 }}>
            <Field label="Mô tả lô hàng"><input value={editing.productSummary} onChange={e => setEditing({ ...editing, productSummary: e.target.value })} /></Field>
          </div>
          <div style={{ marginTop: 10 }}>
            <Field label="Ghi chú hải quan"><input value={editing.notes || ''} onChange={e => setEditing({ ...editing, notes: e.target.value })} /></Field>
          </div>
        </Modal>
      )}

      {clearing && (
        <Modal title={`Hoàn tất Nợ C/O cho Tờ khai ${clearing.declNo}`} onClose={() => setClearing(null)}
          footer={
            <>
              <button type="button" className="btn gray sm" onClick={() => setClearing(null)}>Đóng</button>
              <button type="button" className="btn success sm" onClick={submitClear}>Xác nhận Đã nộp C/O</button>
            </>
          }>
          <div className="form-grid">
            <Field label="Chọn C/O đã cấp từ hệ thống">
              <select value={clearCoId} onChange={e => {
                const c = cos.find(x => x.id === Number(e.target.value))
                setClearCoId(e.target.value)
                if (c) setClearCoNo(c.coNumber)
              }}>
                <option value="">— Nhập số C/O thủ công —</option>
                {cos.map(c => <option key={c.id} value={c.id}>{c.coNumber} · {c.formType} · {c.statusText}</option>)}
              </select>
            </Field>
            <Field label="Số chứng nhận C/O *"><input className="mono" value={clearCoNo} onChange={e => setClearCoNo(e.target.value)} placeholder="VD: VN-FE-2026-0001" /></Field>
          </div>
        </Modal>
      )}
    </>
  )
}
