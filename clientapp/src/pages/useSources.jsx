// Mỗi nguồn dữ liệu của bảng điều hành tải, báo lỗi và thử lại riêng: một API hỏng không làm trống cả trang.
import React, { useCallback, useEffect, useState } from 'react'

/** sources: { key: () => Promise }. Trả về data theo key và part(key) cho <Part of>. */
export function useSources(sources) {
  const [data, setData] = useState({})
  const [failed, setFailed] = useState({})
  const load = useCallback((key) => {
    setFailed(f => ({ ...f, [key]: false }))
    // Máy chủ vừa thức dậy trả lỗi 5xx vài giây đầu: thử lại ngầm rồi mới báo. Lỗi quyền (4xx) báo ngay.
    const attempt = (left) => sources[key]().then(r => setData(d => ({ ...d, [key]: r ?? {} }))).catch(e => (left && !(e?.status < 500) ? setTimeout(() => attempt(left - 1), 2500) : setFailed(f => ({ ...f, [key]: true }))))
    attempt(8)
  }, [sources])
  useEffect(() => { Object.keys(sources).forEach(load) }, [load, sources])
  return { data, part: (key) => ({ data: data[key], failed: failed[key], retry: () => load(key) }) }
}

export function Part({ of, height, children }) {
  if (of.failed) return <p className="ds-failed" role="alert">Không tải được phần này. <button type="button" onClick={of.retry}>Thử lại</button></p>
  if (!of.data) return <div className="vc-skel" style={{ height }} role="status" aria-label="Đang tải" />
  return children
}
