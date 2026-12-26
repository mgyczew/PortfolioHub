const form = document.getElementById('sso');
const ticketField = document.getElementById('ticket');
const statusMessage = document.getElementById('launch-status');
const continueButton = document.getElementById('continue-button');
let preparing = false;

async function prepareLaunch() {
  if (preparing) return;
  preparing = true;
  continueButton.disabled = true;
  continueButton.textContent = 'Łączymy z aplikacją…';
  try {
    const response = await fetch(form.dataset.prepareUrl, {
      method: 'POST',
      headers: { Accept: 'application/json' },
      cache: 'no-store'
    });
    if (!response.ok) {
      const problem = await response.json().catch(() => null);
      throw new Error(problem?.detail ?? 'Nie udało się połączyć z aplikacją. Spróbuj ponownie.');
    }

    const launch = await response.json();
    form.action = launch.action;
    ticketField.value = launch.ticket;
    statusMessage.textContent = 'Połączenie gotowe. Otwieramy aplikację…';
    form.requestSubmit();
  } catch (error) {
    statusMessage.textContent = error instanceof Error
      ? error.message
      : 'Nie udało się połączyć z aplikacją. Spróbuj ponownie.';
    continueButton.disabled = false;
    continueButton.textContent = 'Spróbuj ponownie';
  } finally {
    preparing = false;
  }
}

form.addEventListener('submit', event => {
  if (!ticketField.value) {
    event.preventDefault();
    prepareLaunch();
  }
});
window.setTimeout(prepareLaunch, 350);
