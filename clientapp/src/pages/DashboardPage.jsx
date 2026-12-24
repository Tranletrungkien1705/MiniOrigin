/**
 * DashboardPage.jsx: màn chân trời. Số và việc cần làm nằm trên trời, cánh đồng dưới chân, mỗi luống một nơi xuất xứ.
 */
import React, { useEffect, useMemo } from 'react'
import { useNavigate } from 'react-router-dom'
import { api, fmtUsd, fmtNum } from '../api'
import { VinaWorkflowMap, useVinaPageExport } from '../vinacore-ui/index.js'
import { VinaScene } from '../scene/VinaScene.jsx'
import { Part, useSources } from './useSources.jsx'
import '@fontsource-variable/lora/wght.css'
import './dashboard.css'

const body = (p) => p.then((r) => r.data)
const SOURCES = {
  dash: () => body(api.dashboard()),
  lots: () => body(api.lots()),
  cos: () => body(api.cos()),
  customs: () => body(api.customs()),
  bi: () => body(api.originBi()),
  ftas: () => body(api.ftas()),
  hsCodes: () => body(api.hsCodes()),
  products: () => body(api.products()),
}
const rowsOf = (v) => (Array.isArray(v) ? v : v?.items || [])
const totalOf = (v) => v?.totalCount ?? rowsOf(v).length
const placeOf = (l) => (l.origin || 'Chưa khai nơi xuất xứ').split(' — ')

export function Dashboard() {
  const nav = useNavigate()
  const { data, part } = useSources(SOURCES)
  const d = data.dash
  const bi = data.bi
  const lots = rowsOf(data.lots)
  const cos = rowsOf(data.cos)
  const customs = rowsOf(data.customs)
  const ready = data.lots && data.cos

  useEffect(() => {
    const onRefresh = () => Object.keys(SOURCES).forEach((k) => part(k).retry())
    window.addEventListener('miniorigin-refresh', onRefresh)
    return () => window.removeEventListener('miniorigin-refresh', onRefresh)
  }, []) // eslint-disable-line react-hooks/exhaustive-deps

  useVinaPageExport({
    title: 'Tổng quan xuất xứ hàng hóa',
    onExportExcel: () => api.exportOriginExcel(),
    onExportPdf: () => api.exportOriginPdf()
  }, [])

  const issued = useMemo(() => new Set(cos.filter((c) => c.status === 4).map((c) => c.lotId)), [data.cos]) // eslint-disable-line react-hooks/exhaustive-deps
  const covered = lots.filter((l) => issued.has(l.id)).length
  const places = useMemo(() => {
    if (!ready) return null
    const map = new Map()
    for (const l of lots) {
      const [first, ...rest] = placeOf(l)
      const key = l.origin || first
      const p = map.get(key) || { name: first, full: [first, ...rest].join(', '), lots: 0, done: 0 }
      p.lots += 1
      if (issued.has(l.id)) p.done += 1
      map.set(key, p)
    }
    return [...map.values()].sort((a, b) => b.lots - a.lots || b.done - a.done).slice(0, 6)
  }, [data.lots, issued, ready]) // eslint-disable-line react-hooks/exhaustive-deps

  const debt = customs.filter((x) => x.coDebtStatus !== 'Cleared')
  const overdue = debt.filter((x) => x.coDebtStatus === 'Overdue')
  const pending = cos.filter((c) => c.status < 4)
  const recalledCount = lots.filter((l) => l.status === 3).length
  const meta = { ftas: totalOf(data.ftas), hsCodes: totalOf(data.hsCodes), products: totalOf(data.products), pendingCo: pending.length, coDebt: debt.length, overdueDebt: overdue.length }

  const todos = [
    [overdue.length, 'tờ khai nợ C/O quá hạn', '/customs', 'late'],
    [debt.length - overdue.length, 'tờ khai còn nợ C/O', '/customs'],
    [pending.length, 'hồ sơ C/O chờ cấp', '/co-certificates'],
    [recalledCount, 'lô đang thu hồi', '/trace', 'late'],
  ].filter(([n]) => n > 0)

  const workflowSteps = [
    {
      id: 'b1', stepNo: 1, phase: 'input',
      title: 'Hiệp định, mã HS và quy tắc xuất xứ',
      subtitle: 'Biểu thuế, hạn ngạch và quy tắc từng mặt hàng',
      role: 'Xuất nhập khẩu',
      count: `${meta.ftas} FTA · ${meta.hsCodes} HS`,
      status: 'ok',
      to: '/masters/ftas?tab=ftas'
    },
    {
      id: 'b2', stepNo: 2, phase: 'input',
      title: 'Định mức nguyên liệu',
      subtitle: 'Phần trong nước và phần nhập khẩu của mỗi sản phẩm',
      role: 'Sản xuất',
      count: meta.products,
      countLabel: 'sản phẩm',
      status: 'ok',
      to: '/products'
    },
    {
      id: 'b3', stepNo: 3, phase: 'process',
      title: 'Tính hàm lượng khu vực (RVC)',
      subtitle: 'Cần đạt từ 40% trở lên',
      role: 'Kỹ thuật',
      count: `${bi?.summary?.avgRvcPct ?? 0}%`,
      countLabel: 'RVC trung bình',
      status: (bi?.summary?.avgRvcPct ?? 0) >= 40 ? 'ok' : 'warn',
      to: '/rvc-simulator?tab=mass-balance',
      passLabel: 'Bước 4 · Nộp C/O ECOSYS',
      passRoute: '/co-certificates',
      failLabel: 'Điều chỉnh Định mức BOM',
      failRoute: '/products'
    },
    {
      id: 'b4', stepNo: 4, phase: 'approve',
      title: 'Duyệt và nộp C/O',
      subtitle: 'Hai người duyệt, gửi hồ sơ ECOSYS',
      role: 'Kiểm soát',
      count: meta.pendingCo,
      countLabel: 'hồ sơ chờ',
      pendingCount: meta.pendingCo,
      status: meta.pendingCo > 0 ? 'warn' : 'ok',
      to: '/co-certificates',
      passLabel: 'Bước 5 · Quản lý Lô VNACCS',
      passRoute: '/customs',
      failLabel: 'Kiểm tra Hồ sơ RVC',
      failRoute: '/co-rvc'
    },
    {
      id: 'b5', stepNo: 5, phase: 'process',
      title: 'Tờ khai và nợ C/O',
      subtitle: 'Phân luồng hải quan, nộp C/O trong 30 ngày',
      role: 'Hải quan',
      count: meta.coDebt,
      countLabel: 'nợ C/O',
      pendingCount: meta.coDebt,
      status: meta.overdueDebt > 0 ? 'danger' : meta.coDebt > 0 ? 'warn' : 'ok',
      to: '/customs',
      passLabel: 'Bước 7 · Tiết kiệm Thuế',
      passRoute: '/reports',
      failLabel: 'Bước 6 · khóa lô thu hồi',
      failRoute: '/trace'
    },
    {
      id: 'b6', stepNo: 6, phase: 'finance',
      title: 'Truy vết và thu hồi',
      subtitle: 'Tìm lô liên quan, khóa lô lỗi',
      role: 'QA/QC',
      count: recalledCount > 0 ? `${recalledCount} thu hồi` : `${d?.events ?? 0} sự kiện`,
      status: recalledCount > 0 ? 'danger' : 'ok',
      to: '/trace'
    },
    {
      id: 'b7', stepNo: 7, phase: 'done',
      title: 'Thuế tiết kiệm',
      subtitle: 'Thuế nhập khẩu giảm nhờ C/O',
      role: 'Quản lý',
      count: fmtUsd(bi?.summary?.totalDutySaved ?? 0),
      status: 'ok',
      to: '/reports'
    }
  ]

  const funnel = bi?.coFunnel || []
  const widest = Math.max(1, ...funnel.map((x) => x.count))

  return (
    <div className="hz" data-dash="chan-troi">
      <section className="hz-sky">
        <VinaScene className="hz-scene" load={() => import('../scene/farm.js')} data={places} label="Cánh đồng xuất xứ, mỗi luống một nơi" onPick={() => nav('/lots')}
          items={(places || []).map((p) => ({ label: p.full, note: `${fmtNum(p.done)}/${fmtNum(p.lots)} lô có chứng nhận` }))} />
        <div className="hz-head">
          <Part of={part('lots').data ? part('cos') : part('lots')} height={190}>
            <h1><b>{fmtNum(covered)}</b><span>lô có chứng nhận xuất xứ<small>trong {fmtNum(lots.length)} lô đang theo dõi</small></span></h1>
          </Part>
        </div>
        <nav className="hz-todo" aria-label="Việc cần làm">
          <Part of={part('cos').data ? part('customs') : part('cos')} height={120}>
            {todos.length === 0 ? <p>Không còn việc chờ.</p> : todos.map(([n, label, to, tone]) => <button type="button" key={label} className={tone} onClick={() => nav(to)}><b>{fmtNum(n)}</b>{label}</button>)}
          </Part>
        </nav>
      </section>

      <div className="hz-soil">
        <section>
          <header><h2>Lô mới về</h2><button type="button" onClick={() => nav('/lots')}>Tất cả lô</button></header>
          <Part of={part('lots')} height={340}>
            {lots.length === 0 ? <p>Chưa có lô nào.</p> : (
              <ol className="hz-lots">
                {lots.slice(0, 7).map((l) => (
                  <li key={l.id}><button type="button" onClick={() => nav(`/lots/${encodeURIComponent(l.code)}`)}>
                    <strong>{l.productName}</strong>
                    <span>{placeOf(l).join(', ')}</span>
                    <em>{fmtNum(l.quantity)} {l.unit}</em>
                    <i className={issued.has(l.id) ? 'ok' : ''}>{issued.has(l.id) ? 'Có C/O' : l.statusText}</i>
                  </button></li>
                ))}
              </ol>
            )}
          </Part>
        </section>
        <section>
          <header><h2>Hồ sơ C/O</h2><button type="button" onClick={() => nav('/co-certificates')}>Mở hồ sơ</button></header>
          <Part of={part('bi')} height={340}>
            <ul className="hz-funnel">{funnel.map((x) => <li key={x.status}><span>{x.label.replace(/\s*\(.*\)/, '').replace('>=40%', 'từ 40%')}</span><i style={{ width: `${(x.count / widest) * 100}%` }} /><b>{fmtNum(x.count)}</b></li>)}</ul>
            <p className="hz-tax">Thuế nhập khẩu đã giảm nhờ C/O <b>{fmtUsd(bi?.summary?.totalDutySaved)}</b></p>
          </Part>
        </section>
      </div>

      <VinaWorkflowMap title="Từ nguyên liệu tới tờ khai" subtitle="" steps={d && bi && ready ? workflowSteps : workflowSteps.map((s) => ({ ...s, count: '…' }))} activeStepId="b4" onSelectStep={(step) => (step?.route || step?.to) && nav(step.route || step.to)} />
    </div>
  )
}
