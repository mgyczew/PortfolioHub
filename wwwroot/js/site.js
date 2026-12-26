const grid = document.querySelector('#projects-grid');
const wakeAllButton = document.querySelector('#wake-all');
const progressPanel = document.querySelector('#wake-progress');
const progressLabel = document.querySelector('#progress-label');
const progressCount = document.querySelector('#progress-count');
const progressFill = document.querySelector('#progress-fill');
const statusLabels = {
  sleeping: { text: 'Śpi', icon: '🔴' },
  waking: { text: 'Budzi się', icon: '🟡' },
  up: { text: 'Działa', icon: '🟢' },
  unknown: { text: 'Nieznany', icon: '⚪' },
  error: { text: 'Błąd', icon: '⚠️' }
};
let projects = [];
const statusBadges = new Map();
const statusRefreshIntervalMs = 60 * 1000;
const statusRefreshExpiresAt = Date.now() + 24 * 60 * 60 * 1000;
let pollTimer = null;
let statusRefreshTimer = null;
let statusRefreshExpiryTimer = null;

document.querySelector('#year').textContent = new Date().getFullYear();

function makeElement(tag, className, text) {
  const element = document.createElement(tag);
  if (className) element.className = className;
  if (text !== undefined) element.textContent = text;
  return element;
}

function updateStatusBadge(badge, status) {
  const label = statusLabels[status] ?? { text: status, icon: '⚪' };
  badge.dataset.status = status;
  badge.setAttribute('aria-label', `Status: ${label.text}`);
  badge.replaceChildren(makeElement('span', '', label.icon), document.createTextNode(label.text));
}

function renderProjects() {
  statusBadges.clear();
  grid.replaceChildren();

  for (const project of projects) {
    const card = makeElement('article', 'project-card');
    if (project.screenshot) {
      const image = makeElement('img', 'project-image');
      image.src = project.screenshot;
      image.alt = `Zrzut ekranu aplikacji ${project.name}`;
      image.loading = 'lazy';
      card.append(image);
    } else {
      const placeholder = makeElement('div', 'project-image-placeholder', '</>');
      placeholder.setAttribute('aria-hidden', 'true');
      card.append(placeholder);
    }

    const body = makeElement('div', 'project-body');
    const topline = makeElement('div', 'project-topline');
    topline.append(makeElement('h3', '', project.name));
    const badge = makeElement('span', 'status-badge');
    updateStatusBadge(badge, 'sleeping');
    statusBadges.set(project.id, badge);
    topline.append(badge);
    body.append(topline, makeElement('p', 'project-description', project.description));

    const tags = makeElement('div', 'tech-tags');
    for (const tech of project.tech ?? []) tags.append(makeElement('span', 'tech-tag', tech));
    body.append(tags);

    const actions = makeElement('div', 'project-actions');
    const openLink = makeElement('a', 'open-link', 'Otwórz ↗');
    openLink.href = project.openUrl ?? project.url;
    openLink.target = '_blank';
    openLink.rel = 'noopener noreferrer';
    openLink.title = 'Pierwsze wejście może potrwać do minuty, gdy aplikacja się uruchamia';
    actions.append(openLink);

    const repoLink = makeElement('a', 'repo-link', 'Kod ↗');
    repoLink.href = project.repoUrl ?? '#';
    repoLink.target = '_blank';
    repoLink.rel = 'noopener noreferrer';
    repoLink.hidden = !project.repoUrl;
    if (project.repoUrl) actions.append(repoLink);

    const refresh = makeElement('button', 'refresh-button', '↻');
    refresh.type = 'button';
    refresh.setAttribute('aria-label', `Odśwież status projektu ${project.name}`);
    refresh.title = 'Obudź / odśwież status';
    refresh.addEventListener('click', () => wakeProject(project.id, refresh));
    actions.append(refresh);
    body.append(actions);
    card.append(body);
    grid.append(card);
  }
}

function updateProjectStatuses(statuses) {
  const statusById = new Map(statuses.map(status => [status.id, status]));
  for (const project of projects) {
    const badge = statusBadges.get(project.id);
    if (badge) updateStatusBadge(badge, statusById.get(project.id)?.status ?? 'sleeping');
  }
}

function updateProgress(statuses) {
  const upCount = statuses.filter(status => status.status === 'up').length;
  const total = projects.length;
  progressPanel.hidden = total === 0;
  progressCount.textContent = `${upCount} z ${total}`;
  progressLabel.textContent = `Obudzono ${upCount} z ${total} aplikacji`;
  progressFill.style.width = `${total ? (upCount / total) * 100 : 0}%`;
}

async function getStatuses() {
  const response = await fetch('/api/status', { cache: 'no-store' });
  if (!response.ok) throw new Error('Nie udało się pobrać statusów.');
  const statuses = await response.json();
  updateProjectStatuses(statuses);
  updateProgress(statuses);
  return statuses;
}

function startPolling(targetId = null) {
  if (pollTimer) clearInterval(pollTimer);
  if (statusRefreshTimer) clearInterval(statusRefreshTimer);
  statusRefreshTimer = null;
  wakeAllButton.disabled = true;

  const poll = async () => {
    try {
      const statuses = await getStatuses();
      const relevantStatuses = targetId
        ? statuses.filter(status => status.id === targetId)
        : statuses;
      const finished = relevantStatuses.every(status =>
        status.status === 'up' || status.status === 'error');
      if (finished) stopPolling();
    } catch (error) {
      progressLabel.textContent = error.message;
      stopPolling();
    }
  };

  pollTimer = setInterval(poll, 3000);
  poll();
}

function stopPolling() {
  if (pollTimer) clearInterval(pollTimer);
  pollTimer = null;
  wakeAllButton.disabled = false;
  startStatusRefresh();
}

function startStatusRefresh() {
  if (statusRefreshTimer) clearInterval(statusRefreshTimer);
  const remainingTime = statusRefreshExpiresAt - Date.now();
  if (remainingTime <= 0) return;

  if (!statusRefreshExpiryTimer) {
    statusRefreshExpiryTimer = setTimeout(() => {
      if (statusRefreshTimer) clearInterval(statusRefreshTimer);
      statusRefreshTimer = null;
      statusRefreshExpiryTimer = null;
    }, remainingTime);
  }

  statusRefreshTimer = setInterval(async () => {
    try {
      await getStatuses();
    } catch (error) {
      progressLabel.textContent = error.message;
    }
  }, statusRefreshIntervalMs);
}

async function wakeAll() {
  wakeAllButton.disabled = true;
  progressPanel.hidden = projects.length === 0;
  progressLabel.textContent = 'Wysyłanie próśb o uruchomienie…';
  try {
    const response = await fetch('/api/wake', { method: 'POST' });
    if (!response.ok) throw new Error('Nie udało się uruchomić projektów.');
    startPolling();
  } catch (error) {
    progressLabel.textContent = error.message;
    wakeAllButton.disabled = false;
    startStatusRefresh();
  }
}

async function wakeProject(id, button) {
  button.disabled = true;
  try {
    const response = await fetch(`/api/wake/${encodeURIComponent(id)}`, { method: 'POST' });
    if (!response.ok) throw new Error('Nie udało się uruchomić projektu.');
    startPolling(id);
  } catch (error) {
    progressPanel.hidden = false;
    progressLabel.textContent = error.message;
  } finally {
    button.disabled = false;
  }
}

async function loadAnalytics() {
  const visitorTotal = document.querySelector('#total-visitors');
  const visitTotal = document.querySelector('#total-visits');
  const visitsList = document.querySelector('#visits-list');

  try {
    const response = await fetch('/api/analytics', { cache: 'no-store' });
    if (!response.ok) throw new Error('Nie udało się pobrać statystyk.');
    const analytics = await response.json();

    visitorTotal.textContent = analytics.uniqueVisitors.toLocaleString('pl-PL');
    visitTotal.textContent = analytics.totalVisits.toLocaleString('pl-PL');
    visitsList.replaceChildren();

    if (!analytics.days.length) {
      visitsList.append(makeElement('p', 'loading-message', 'Brak zapisanych odwiedzin.'));
      return;
    }

    for (const day of analytics.days) {
      const date = new Date(`${day.date}T12:00:00`);
      const dateLabel = date.toLocaleDateString('pl-PL', {
        day: 'numeric',
        month: 'long',
        year: 'numeric'
      });
      const row = makeElement('div', 'visit-day');
      row.append(makeElement('span', 'visit-day-date', dateLabel));

      const values = makeElement('div', 'visit-day-values');
      const visits = makeElement('span', '', '');
      visits.append(makeElement('strong', '', day.visits.toLocaleString('pl-PL')),
        document.createTextNode(` wejść`));
      const visitors = makeElement('span', '', '');
      visitors.append(makeElement('strong', '', day.uniqueVisitors.toLocaleString('pl-PL')),
        document.createTextNode(` osób`));
      values.append(visits, visitors);
      row.append(values);
      visitsList.append(row);
    }
  } catch (error) {
    visitorTotal.textContent = '0';
    visitTotal.textContent = '0';
    visitsList.replaceChildren(makeElement('p', 'error-message', error.message));
  }
}

async function initialize() {
  try {
    const response = await fetch('/api/projects');
    if (!response.ok) throw new Error('Nie udało się załadować projektów.');
    projects = await response.json();
    renderProjects();
    wakeAllButton.addEventListener('click', wakeAll);
    await Promise.all([wakeAll(), loadAnalytics()]);
  } catch (error) {
    grid.replaceChildren(makeElement('p', 'error-message', error.message));
    wakeAllButton.disabled = false;
  }
}

initialize();
