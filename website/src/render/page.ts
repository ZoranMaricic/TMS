/**
 * Renders the whole one-page site for a language as an HTML string.
 * Pure (no DOM access): used by the Vite pre-render plugin at build time
 * and by the client when the visitor switches language.
 */
import { messages, type Lang, type Messages } from '../i18n/index.ts';
import { brickbyteLogo } from './brickbyteLogo.ts';
import { each, esc, icons } from './html.ts';
import { driverStopMock, driverTripsMock, financeMock, orderMock, overviewMock, plannerMock } from './mockups.ts';

const NAV_SECTIONS = ['flow', 'planner', 'driver', 'finance', 'principles'] as const;

function header(m: Messages, lang: Lang): string {
  const otherLang: Lang = lang === 'sr' ? 'en' : 'sr';
  const otherName = otherLang === 'en' ? 'English' : 'Srpski';
  const otherHtmlLang = messages[otherLang].meta.htmlLang;
  return `
<header class="site-header">
  <div class="container header-inner">
    <a class="brand" href="#top" aria-label="${esc(m.a11y.home)}"><span class="brand-mark" aria-hidden="true">TMS</span></a>
    <nav class="site-nav" id="site-nav" aria-label="${esc(m.a11y.mainNav)}">
      <ul>
        ${each(NAV_SECTIONS, (id) => `<li><a href="#${id}">${esc(m.nav[id])}</a></li>`)}
        <li class="nav-demo"><a href="#demo">${esc(m.nav.demo)}</a></li>
      </ul>
    </nav>
    <div class="header-tools">
      <button type="button" class="tool-btn lang-btn" id="lang-toggle" data-lang="${otherLang}" title="${esc(m.a11y.switchLanguage)}">
        ${icons.globe}<span lang="${otherHtmlLang}">${otherName}</span>
      </button>
      <div class="theme-switch" role="group" aria-label="${esc(m.a11y.theme)}">
        <button type="button" class="tool-btn" data-theme-choice="light" aria-pressed="false" title="${esc(m.a11y.themeLight)}">${icons.sun}<span class="sr-only">${esc(m.a11y.themeLight)}</span></button>
        <button type="button" class="tool-btn" data-theme-choice="dark" aria-pressed="false" title="${esc(m.a11y.themeDark)}">${icons.moon}<span class="sr-only">${esc(m.a11y.themeDark)}</span></button>
        <button type="button" class="tool-btn" data-theme-choice="system" aria-pressed="true" title="${esc(m.a11y.themeSystem)}">${icons.system}<span class="sr-only">${esc(m.a11y.themeSystem)}</span></button>
      </div>
      <a class="btn btn-primary header-cta" href="#demo">${esc(m.nav.demo)}</a>
      <button type="button" class="tool-btn menu-btn" id="menu-toggle" aria-expanded="false" aria-controls="site-nav"
        data-label-open="${esc(m.a11y.openMenu)}" data-label-close="${esc(m.a11y.closeMenu)}">
        <span class="icon-open">${icons.menu}</span><span class="icon-close">${icons.close}</span><span class="sr-only menu-label">${esc(m.a11y.openMenu)}</span>
      </button>
    </div>
  </div>
</header>`;
}

function sectionHead(eyebrow: string, title: string, lead: string, id: string): string {
  return `
<div class="section-head">
  <p class="eyebrow">${esc(eyebrow)}</p>
  <h2 id="${id}-title">${esc(title)}</h2>
  <p class="lead">${esc(lead)}</p>
</div>`;
}

function figure(shot: string, caption: string, extraClass = ''): string {
  return `<figure class="figure ${extraClass}">${shot}<figcaption>${esc(caption)}</figcaption></figure>`;
}

function hero(m: Messages): string {
  const h = m.hero;
  return `
<section class="hero" aria-labelledby="hero-title">
  <div class="container">
    <div class="hero-copy">
      <p class="eyebrow">${esc(h.eyebrow)}</p>
      <h1 id="hero-title">${esc(h.title)}</h1>
      <p class="hero-lead">${esc(h.lead)}</p>
      <div class="hero-actions">
        <a class="btn btn-primary btn-lg" href="#demo">${esc(h.ctaPrimary)}</a>
        <a class="btn btn-outline btn-lg" href="#flow">${esc(h.ctaSecondary)} ${icons.arrow}</a>
      </div>
      <ul class="hero-points">${each(h.points, (p) => `<li><span class="check" aria-hidden="true">✓</span>${esc(p)}</li>`)}</ul>
    </div>
    ${figure(overviewMock(m.mock), h.caption, 'hero-figure')}
  </div>
</section>`;
}

function roles(m: Messages): string {
  return `
<section class="roles" aria-labelledby="roles-title">
  <div class="container">
    <div class="roles-head">
      <h2 id="roles-title">${esc(m.roles.title)}</h2>
      <p class="lead">${esc(m.roles.lead)}</p>
    </div>
    <ul class="roles-list">
      ${each(m.roles.items, (r) => `<li><span class="role-name">${esc(r.name)}</span><span class="role-q">${esc(r.question)}</span></li>`)}
    </ul>
  </div>
</section>`;
}

function statusLegend(m: Messages): string {
  const l = m.mock.legend;
  const items: Array<[string, string, string]> = [
    ['done', '✓', l.done],
    ['progress', '●', l.progress],
    ['problem', '!', l.problem],
    ['empty', '○', l.empty],
  ];
  return `
<div class="legend">
  <p class="legend-title">${esc(m.flow.legendTitle)}</p>
  <ul>${each(items, ([k, sym, label]) => `<li><span class="legend-sw is-${k}" aria-hidden="true"></span><span class="legend-sym" aria-hidden="true">${sym}</span>${esc(label)}</li>`)}</ul>
</div>`;
}

function flow(m: Messages): string {
  const f = m.flow;
  return `
<section class="section" id="flow" aria-labelledby="flow-title">
  <div class="container">
    ${sectionHead(f.eyebrow, f.title, f.lead, 'flow')}
    <ol class="steps">
      ${each(f.steps, (s, i) => `
      <li class="step">
        <span class="step-num" aria-hidden="true">${String(i + 1).padStart(2, '0')}</span>
        <h3><span class="sr-only">${esc(f.stepLabel)} ${i + 1}: </span>${esc(s.title)}</h3>
        <p class="step-who">${esc(s.who)}</p>
        <p>${esc(s.text)}</p>
      </li>`)}
    </ol>
    <div class="split split-strip">
      <div class="split-copy">
        <h3 class="h3-lg">${esc(f.stripTitle)}</h3>
        <p>${esc(f.stripLead)}</p>
        ${statusLegend(m)}
      </div>
      ${figure(orderMock(m.mock), f.caption)}
    </div>
  </div>
</section>`;
}

function pointsList(points: ReadonlyArray<{ title: string; text: string }>, cls = ''): string {
  return `<ul class="points ${cls}">${each(points, (p) => `<li><h3>${esc(p.title)}</h3><p>${esc(p.text)}</p></li>`)}</ul>`;
}

function planner(m: Messages): string {
  const p = m.planner;
  return `
<section class="section section-alt" id="planner" aria-labelledby="planner-title">
  <div class="container">
    ${sectionHead(p.eyebrow, p.title, p.lead, 'planner')}
    ${figure(plannerMock(m.mock), p.caption, 'figure-wide')}
    ${pointsList(p.points, 'points-4')}
  </div>
</section>`;
}

function driver(m: Messages): string {
  const d = m.driver;
  return `
<section class="section" id="driver" aria-labelledby="driver-title">
  <div class="container split split-driver">
    <div class="split-copy">
      ${sectionHead(d.eyebrow, d.title, d.lead, 'driver')}
      ${pointsList(d.points, 'points-2')}
    </div>
    <div class="phones">
      ${figure(driverTripsMock(m.mock), d.captionTrips, 'phone-figure')}
      ${figure(driverStopMock(m.mock), d.captionStop, 'phone-figure')}
    </div>
  </div>
</section>`;
}

function finance(m: Messages): string {
  const f = m.finance;
  return `
<section class="section section-alt" id="finance" aria-labelledby="finance-title">
  <div class="container">
    ${sectionHead(f.eyebrow, f.title, f.lead, 'finance')}
    <div class="split split-finance">
      ${figure(financeMock(m.mock), f.caption)}
      ${pointsList(f.points, 'points-stack')}
    </div>
  </div>
</section>`;
}

function principles(m: Messages): string {
  const p = m.principles;
  return `
<section class="section" id="principles" aria-labelledby="principles-title">
  <div class="container">
    ${sectionHead(p.eyebrow, p.title, p.lead, 'principles')}
    <ol class="principles">
      ${each(p.items, (it, i) => `<li><span class="principle-num" aria-hidden="true">${i + 1}</span><h3>${esc(it.title)}</h3><p>${esc(it.text)}</p></li>`)}
    </ol>
    <div class="platform">
      <h3 class="h3-lg">${esc(m.platform.title)}</h3>
      ${pointsList(m.platform.items, 'points-4 points-plain')}
    </div>
  </div>
</section>`;
}

function demo(m: Messages): string {
  const d = m.demo;
  const req = `<span class="req">(${esc(d.required)})</span>`;
  return `
<section class="section demo" id="demo" aria-labelledby="demo-title">
  <div class="container split split-demo">
    <div class="split-copy">
      ${sectionHead(d.eyebrow, d.title, d.lead, 'demo')}
      <p class="demo-mail">${esc(d.orWrite)} <a href="mailto:${esc(d.contactEmail)}">${esc(d.contactEmail)}</a></p>
    </div>
    <form class="demo-form" id="demo-form" novalidate
      data-error-required="${esc(d.errorRequired)}" data-error-email="${esc(d.errorEmail)}" data-error-summary="${esc(d.errorSummary)}">
      <div class="form-status" id="form-status" role="status" aria-live="polite" tabindex="-1"></div>
      <div class="field">
        <label for="f-name">${esc(d.name)} ${req}</label>
        <input id="f-name" name="name" type="text" autocomplete="name" required aria-describedby="f-name-err">
        <p class="field-error" id="f-name-err"></p>
      </div>
      <div class="field">
        <label for="f-company">${esc(d.company)} ${req}</label>
        <input id="f-company" name="company" type="text" autocomplete="organization" required aria-describedby="f-company-err">
        <p class="field-error" id="f-company-err"></p>
      </div>
      <div class="field">
        <label for="f-email">${esc(d.email)} ${req}</label>
        <input id="f-email" name="email" type="email" autocomplete="email" required aria-describedby="f-email-err">
        <p class="field-error" id="f-email-err"></p>
      </div>
      <div class="field">
        <label for="f-fleet">${esc(d.fleet)}</label>
        <select id="f-fleet" name="fleet">
          <option value="">${esc(d.fleetPlaceholder)}</option>
          ${each(d.fleetOptions, (o, i) => `<option value="size-${i + 1}">${esc(o)}</option>`)}
        </select>
      </div>
      <div class="field field-full">
        <label for="f-message">${esc(d.message)}</label>
        <textarea id="f-message" name="message" rows="3"></textarea>
      </div>
      <div class="field-full form-actions">
        <button type="submit" class="btn btn-primary btn-lg">${esc(d.submit)}</button>
        <p class="form-note">${esc(d.note)}</p>
      </div>
      <template id="form-success"><p>✓ ${esc(d.success)} <a href="mailto:${esc(d.contactEmail)}">${esc(d.contactEmail)}</a>.</p></template>
    </form>
  </div>
</section>`;
}

function footer(m: Messages): string {
  return `
<footer class="site-footer">
  <div class="container footer-inner">
    <div><span class="brand-mark" aria-hidden="true">TMS</span><p>${esc(m.footer.tagline)}</p></div>
    <p class="footer-note">${esc(m.footer.demoData)}</p>
    <a href="#top">${esc(m.footer.backToTop)} ↑</a>
  </div>
  <div class="container footer-credit">
    <a class="credit-link" href="${esc(m.footer.developerSite)}" rel="noopener">
      <span>${esc(m.footer.developedBy)}</span>${brickbyteLogo}
    </a>
  </div>
</footer>`;
}

export function renderPage(lang: Lang): string {
  const m = messages[lang];
  return `
<a class="skip-link" href="#main">${esc(m.a11y.skip)}</a>
${header(m, lang)}
<main id="main" tabindex="-1">
  ${hero(m)}
  ${roles(m)}
  ${flow(m)}
  ${planner(m)}
  ${driver(m)}
  ${finance(m)}
  ${principles(m)}
  ${demo(m)}
</main>
${footer(m)}`;
}
