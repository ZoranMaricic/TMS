/**
 * Static HTML recreations of the product screens in docs/design/*.dc.html.
 * They are illustrations: no links or buttons inside (nothing focusable),
 * hidden from assistive tech, and described by the surrounding <figcaption>.
 */
import type { Messages } from '../i18n/index.ts';
import { each, esc } from './html.ts';

type Mock = Messages['mock'];

function appWindow(m: Mock, activeIndex: number, user: string, body: string): string {
  return `
<div class="shot" aria-hidden="true">
  <div class="shot-bar"><span class="shot-dots"><i></i><i></i><i></i></span><span class="shot-url">${esc(m.app.domain)}</span></div>
  <div class="m-app">
    <div class="m-side">
      <div class="m-brand"><span class="m-logo">${esc(m.app.logo)}</span><span class="m-brand-text"><b>${esc(m.app.company)}</b><small>${esc(m.app.domain)}</small></span></div>
      ${each(m.app.menu, (item, i) => `<span class="m-nav${i === activeIndex ? ' is-active' : ''}">${esc(item)}${i === 0 ? '<span class="m-count">7</span>' : ''}</span>`)}
      <span class="m-side-fill"></span>
      <span class="m-nav m-nav-quiet">${esc(m.app.settings)}</span>
      <span class="m-user">${esc(user)}</span>
    </div>
    <div class="m-main">${body}</div>
  </div>
</div>`;
}

function flowBars(bars: readonly string[]): string {
  return `<span class="m-bars">${each(bars, (b) => `<span class="m-bar is-${esc(b)}"></span>`)}</span>`;
}

export function overviewMock(m: Mock): string {
  const o = m.overview;
  const body = `
<div class="m-toolbar">
  <span class="m-search"><svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><circle cx="11" cy="11" r="7"/><path d="M20 20l-4-4"/></svg><span>${esc(m.app.search)}</span><kbd>Ctrl K</kbd></span>
  <span class="m-btn m-btn-primary">${esc(m.app.newOrder)} <kbd>N</kbd></span>
</div>
<div class="m-head">
  <div><div class="m-h1">${esc(o.title)}</div><div class="m-sub">${esc(o.subtitle)}</div></div>
  <span class="m-updated">${esc(o.updated)}</span>
</div>
<div class="m-kpis">
  ${each(o.kpis, (k) => `<div class="m-kpi${k.warn ? ' is-warn' : ''}"><span class="m-kpi-label">${esc(k.label)}</span><span class="m-kpi-value">${esc(k.value)}</span><span class="m-kpi-note">${esc(k.note)}</span></div>`)}
</div>
<div class="m-cols-2-1">
  <div class="m-card m-inbox">
    <div class="m-card-head"><span class="m-h2">${esc(o.inboxTitle)}</span><span class="m-chips">${each(o.filters, (f, i) => `<span class="m-chip${i === 0 ? ' is-on' : ''}">${esc(f)}</span>`)}</span></div>
    ${each(o.rows, (r) => `
    <div class="m-row is-${esc(r.level)}">
      <span class="m-row-flag"></span>
      <div class="m-row-text"><div class="m-row-title"><span class="m-tag">${esc(r.tag)} · </span>${esc(r.title)}</div><div class="m-row-detail">${esc(r.detail)}</div></div>
      <span class="m-row-when">${esc(r.when)}</span>
      <span class="m-btn ${r.level === 'urgent' ? 'm-btn-primary' : 'm-btn-outline'} m-row-action">${esc(r.action)}</span>
    </div>`)}
  </div>
  <div class="m-card m-orders">
    <div class="m-card-head"><span class="m-h2">${esc(o.ordersTitle)}</span></div>
    <div class="m-legend-mini"><span>${esc(o.flowLegend)}</span>
      <span class="m-legend-row">
        <span><i class="m-sw is-done"></i>${esc(m.legend.done)}</span>
        <span><i class="m-sw is-progress"></i>${esc(m.legend.progress)}</span>
        <span><i class="m-sw is-problem"></i>${esc(m.legend.problem)}</span>
        <span><i class="m-sw is-empty"></i>${esc(m.legend.empty)}</span>
      </span>
    </div>
    ${each(o.orders, (ord) => `
    <div class="m-order">
      <div class="m-order-head"><b>${esc(ord.id)}</b><span>${esc(ord.route)}</span></div>
      ${flowBars(ord.bars)}
      <span class="m-order-status${ord.warn ? ' is-warn' : ''}">${esc(ord.status)}</span>
    </div>`)}
  </div>
</div>`;
  return appWindow(m, 0, m.app.userDispatcher, body);
}

export function orderMock(m: Mock): string {
  const o = m.order;
  const body = `
<div class="m-crumb">${esc(o.breadcrumb)}</div>
<div class="m-head">
  <div>
    <div class="m-title-line"><span class="m-h1">${esc(o.id)}</span><span class="m-badge">${esc(o.badge)}</span></div>
    <div class="m-sub">${esc(o.summary)}</div>
  </div>
  <div class="m-head-actions">
    <span class="m-btn m-btn-outline">${esc(o.addDocument)}</span>
    <span class="m-disabled-wrap"><span class="m-btn m-btn-disabled">${esc(o.issueInvoice)}</span><small>${esc(o.invoiceReason)}</small></span>
  </div>
</div>
<div class="m-flow">
  ${each(o.segments, (s) => `<div class="m-seg is-${esc(s.state)}"><span class="m-seg-label">${esc(s.label)}</span><span class="m-seg-status">${esc(s.status)}</span><span class="m-seg-detail">${esc(s.detail)}</span></div>`)}
</div>
<div class="m-cols-2-1">
  <div class="m-card">
    <div class="m-card-head"><span class="m-h2">${esc(o.routeTitle)}</span></div>
    <div class="m-route">
      ${each(o.route, (r) =>
        'place' in r && r.place
          ? `<div class="m-route-stop"><i></i><b>${esc(r.place)}</b><span>${esc(r.note)}</span></div>`
          : `<div class="m-route-leg"><i></i><div><b>${esc(r.leg ?? '')}</b><span>${esc(r.note)}</span></div></div>`,
      )}
    </div>
  </div>
  <div class="m-card">
    <div class="m-card-head"><span class="m-h2">${esc(o.historyTitle)}</span></div>
    <div class="m-history">
      ${each(o.history, (h) => `<div class="m-history-item"><i></i><div><b>${esc(h.title)}</b><span>${esc(h.note)}</span></div></div>`)}
    </div>
  </div>
</div>`;
  return appWindow(m, 1, m.app.userDispatcher, body);
}

export function plannerMock(m: Mock): string {
  const p = m.planner;
  const body = `
<div class="m-head">
  <div><div class="m-crumb">${esc(p.breadcrumb)}</div><div class="m-h1">${esc(p.title)}</div></div>
</div>
<div class="m-draft hatch-banner">
  <div><b>${esc(p.draftTitle)}</b><span>${esc(p.draftText)}</span></div>
  <div class="m-draft-actions"><span class="m-warn-text">${esc(p.problems)}</span><span class="m-btn m-btn-primary">${esc(p.confirm)} <kbd>P</kbd></span></div>
</div>
<div class="m-planner">
  <div class="m-card m-lots">
    <div class="m-card-head"><span class="m-h2">${esc(p.lotsTitle)}</span><span class="m-muted-sm">${esc(p.lotsCount)}</span></div>
    ${each(p.lots, (l, i) => `
    <div class="m-lot${l.warn ? ' is-warn' : ''}">
      <div class="m-lot-head"><b>${esc(l.head)}</b><span class="m-grip">⋮⋮</span></div>
      <span>${esc(l.order)}</span>
      <span class="m-lot-note">${esc(l.note)}</span>
      ${i === 0 ? `<span class="m-lot-actions"><span class="m-btn m-btn-outline m-btn-sm">${esc(p.assign)}</span><span class="m-link">${esc(p.split)}</span></span>` : ''}
    </div>`)}
  </div>
  <div class="m-trips">
    <div class="m-card m-trip is-draft">
      <div class="m-card-head"><span class="m-title-line"><span class="m-h2">${esc(p.tripId)}</span><span class="m-badge is-soft">${esc(p.tripBadge)}</span></span><span class="m-muted-sm">${esc(p.tripMeta)}</span></div>
      <div class="m-stops">${each(p.stops, (s) => `<div class="m-stop"><b>${esc(s.name)}</b><span>${esc(s.place)}</span><span>${esc(s.load)}</span></div>`)}</div>
      <div class="m-chart">
        <span class="m-chart-title">${esc(p.chartTitle)}</span>
        <div class="m-chart-bars">
          ${each(p.segments, (s) => `<div class="m-chart-col${s.over ? ' is-over' : ''}"><span>${esc(s.value)}</span><i style="height:${s.height}px"></i></div>`)}
        </div>
        <div class="m-chart-labels">${each(p.segments, (s) => `<span${s.over ? ' class="is-over"' : ''}>${esc(s.label)}</span>`)}</div>
      </div>
      <div class="m-alert"><span><b>${esc(p.alertStrong)}</b> ${esc(p.alertText)}</span><span class="m-alert-actions"><span class="m-btn m-btn-warn">${esc(p.reorder)}</span><span class="m-btn m-btn-warn">${esc(p.move)}</span></span></div>
    </div>
    <div class="m-card m-trip-confirmed">
      <span class="m-title-line"><span class="m-h2">${esc(p.confirmedId)}</span><span class="m-badge">${esc(p.confirmedBadge)}</span><span class="m-muted-sm">${esc(p.confirmedMeta)}</span></span>
      <span class="m-muted-sm">${esc(p.confirmedEta)}</span>
    </div>
  </div>
  <div class="m-card m-resources">
    <div class="m-card-head"><span class="m-h2">${esc(p.resourcesTitle)}</span><span class="m-muted-sm">${esc(p.resourcesHours)}</span></div>
    ${each(p.resources, (r) => `
    <div class="m-res">
      <div class="m-res-head"><b>${esc(r.name)}</b><span class="${r.warn ? 'm-warn-text' : 'm-muted-sm'}">${esc(r.state)}</span></div>
      <div class="m-res-track">${each(r.bars, (b) => `<i class="is-${esc(b.kind)}" style="left:${b.from}%;width:${b.width}%"></i>`)}</div>
      <span class="m-muted-sm">${esc(r.note)}</span>
    </div>`)}
    <div class="m-res-legend">${each(p.resourceLegend, (l) => `<span>${esc(l)}</span>`)}</div>
  </div>
</div>`;
  return appWindow(m, 2, m.app.userDispatcher, body);
}

export function driverTripsMock(m: Mock): string {
  const d = m.driverTrips;
  return `
<div class="phone" aria-hidden="true"><div class="phone-screen">
  <div class="p-header"><div class="p-header-text"><b>${esc(d.title)}</b><small>${esc(d.who)}</small></div><span class="p-online"><i></i>${esc(d.online)}</span></div>
  <div class="p-body">
    <div class="p-alert"><b>${esc(d.alertTitle)}</b><span>${esc(d.alertText)}</span></div>
    <div class="p-card p-current">
      <span class="p-tag">${esc(d.currentTag)}</span>
      <b class="p-big">${esc(d.currentTrip)}</b>
      <span>${esc(d.nextLabel)} <b>${esc(d.nextStop)}</b> · ${esc(d.nextWindow)}</span>
      <span class="m-bars p-bars"><span class="m-bar is-done"></span><span class="m-bar is-done"></span><span class="m-bar is-problem"></span><span class="m-bar is-empty"></span></span>
      <span class="p-muted">${esc(d.progress)}</span>
      <span class="p-primary">${esc(d.review)}</span>
    </div>
    <span class="p-section">${esc(d.upcomingTitle)}</span>
    <div class="p-card p-list"><div><b>${esc(d.upcoming.id)}</b><span>${esc(d.upcoming.route)}</span></div><span>›</span></div>
    <span class="p-section">${esc(d.pastTitle)}</span>
    <div class="p-card p-list"><div><b>${esc(d.past.id)}</b><span>${esc(d.past.route)}</span></div><span>›</span></div>
  </div>
</div></div>`;
}

export function driverStopMock(m: Mock): string {
  const d = m.driverStop;
  return `
<div class="phone" aria-hidden="true"><div class="phone-screen">
  <div class="p-header"><span class="p-back">‹</span><div class="p-header-text is-center"><b>${esc(d.trip)}</b><small>${esc(d.stopOf)}</small></div><span class="p-online"><i></i>${esc(d.online)}</span></div>
  <span class="m-bars p-bars p-bars-top"><span class="m-bar is-done"></span><span class="m-bar is-done"></span><span class="m-bar is-problem"></span><span class="m-bar is-empty"></span></span>
  <div class="p-body">
    <div class="p-card">
      <span class="p-tag is-warn">${esc(d.tag)}</span>
      <b class="p-place">${esc(d.place)}</b>
      <span>${esc(d.window)}</span>
      <span class="p-muted">${esc(d.contact)}</span>
      <span class="p-two"><span class="p-outline">${esc(d.navigate)}</span><span class="p-outline">${esc(d.call)}</span></span>
    </div>
    <div class="p-card"><span class="p-tag">${esc(d.cargoLabel)}</span><b>${esc(d.cargo)}</b><span class="p-muted">${esc(d.cargoNote)}</span></div>
    <div class="p-card"><span class="p-tag">${esc(d.instructionsLabel)}</span><span>${esc(d.instructions)}</span></div>
    <div class="p-tiles">${each(d.tiles, (t) => `<span class="p-tile"><b>${esc(t.title)}</b><small>${esc(t.note)}</small></span>`)}</div>
  </div>
  <div class="p-footer"><span class="p-cta">${esc(d.primary)}</span><small>${esc(d.nextHint)}</small></div>
</div></div>`;
}

export function financeMock(m: Mock): string {
  const f = m.finance;
  const body = `
<div class="m-crumb">${esc(f.breadcrumb)}</div>
<div class="m-head"><div class="m-title-line"><span class="m-h1">${esc(f.title)}</span><span class="m-badge is-soft">${esc(f.badge)}</span></div></div>
<div class="m-kpis m-kpis-3">
  ${each(f.kpis, (k) => `<div class="m-kpi"><span class="m-kpi-label">${esc(k.label)}</span><span class="m-kpi-value">${esc(k.value)}</span><span class="m-basis">${esc(k.basis)}</span><span class="m-kpi-note">${esc(k.note)}</span></div>`)}
</div>
<div class="m-cols-2-1">
  <div class="m-card">
    <div class="m-card-head is-stack"><span class="m-h2">${esc(f.invoiceTitle)}</span><span class="m-muted-sm">${esc(f.invoiceMeta)}</span></div>
    <div class="m-paid">${each(f.paidParts, (p, i) => `<span class="is-${i + 1}" style="flex-basis:${p.share}%">${esc(p.label)}</span>`)}</div>
    <table class="m-table">
      <thead><tr>${each(f.table.head, (h) => `<th>${esc(h)}</th>`)}</tr></thead>
      <tbody>${each(f.table.rows, (row) => `<tr>${each(row, (c) => `<td>${esc(c)}</td>`)}</tr>`)}</tbody>
    </table>
    <div class="m-closed">${esc(f.closed)}</div>
  </div>
  <div class="m-card">
    <div class="m-card-head"><span class="m-h2">${esc(f.prereqTitle)}</span></div>
    <ul class="m-checks">${each(f.prereqs, (p) => `<li>${esc(p)}</li>`)}</ul>
  </div>
</div>`;
  return appWindow(m, 4, m.app.userAccountant, body);
}
