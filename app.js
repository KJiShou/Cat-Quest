const tabs = [...document.querySelectorAll('#tabs button')];
const preview = document.querySelector('#preview');
const language = document.querySelector('#language');
const labels = [...document.querySelectorAll('[data-zh]')];
labels.forEach(el => el.dataset.en = el.textContent);
let selected = 0;
function select(index) {
  selected = index;
  tabs.forEach((tab,i) => tab.setAttribute('aria-pressed',i === index));
  preview.href = ['dashboard','focus','equipment','boss'][index] + '.png';
  preview.firstChild.src = preview.href;
  preview.firstChild.alt = tabs[index].textContent;
}
tabs.forEach((tab,i) => tab.onclick = () => select(i));
function translate(zh) {
  document.documentElement.lang = zh ? 'zh-CN' : 'en';
  language.textContent = zh ? 'EN' : '中文';
  labels.forEach(el => el.textContent = zh ? el.dataset.zh : el.dataset.en);
  select(selected);
}
translate(navigator.language.startsWith('zh'));
language.onclick = () => translate(document.documentElement.lang === 'en');

const repository = 'KJiShou/Cat-Quest';
async function updateDownloads() {
  const response = await fetch('https://api.github.com/repos/'+repository+'/releases/latest');
  if (!response.ok) throw Error(response.status);
  const release = await response.json();
  const formats = [/-win-x64\.zip$/i, /-mac-arm64\.dmg$/i, /-android-arm64\.apk$/i];
  const urls = formats.map(pattern => release.assets.find(asset => pattern.test(asset.name))?.browser_download_url);
  if (!urls.every(url => url?.startsWith('https://github.com/'+repository+'/releases/download/'))) {
    throw Error('Incomplete release');
  }
  document.querySelectorAll('.downloads a').forEach((link,i) => link.href = urls[i]);
  document.querySelector('#version b').textContent = release.tag_name;
}
updateDownloads().catch(error => {
  document.querySelector('#version span').hidden = true;
  console.warn('Using bundled download links',error);
});
const pet = document.querySelector('[data-pet]');

const sprite = pet.querySelector('span');
const motion = matchMedia('(prefers-reduced-motion: reduce)');
const slash = new Image();
slash.src = 'slash.webp';
let attacking = false;
let start = performance.now();
let previous = -1;
let request;

function animate(now) {
  let elapsed = Math.floor(Math.max(0, now - start) * 24 / 1000);
  if (attacking && elapsed >= 12) {
    attacking = false;
    pet.classList.remove('attacking');
    start = now;
    elapsed = 0;
  }
  const frame = attacking ? elapsed : motion.matches ? 0 : elapsed % 15;
  const columns = attacking ? 4 : 5;
  if (frame !== previous) {
    sprite.style.backgroundPosition =
      (frame % columns) * 100 / (columns - 1) + '% ' + Math.floor(frame / columns) * 50 + '%';
    previous = frame;
  }
  if (attacking || !motion.matches) request = requestAnimationFrame(animate);
}
function restart() {
  cancelAnimationFrame(request);
  start = performance.now();
  animate(start);
}
pet.addEventListener('click', async () => {
  if (attacking) return;
  try {
    await slash.decode();
  } catch {
    slash.src = 'slash.webp';
    return;
  }
  if (attacking) return;
  attacking = true;
  pet.classList.add('attacking');
  restart();
});
motion.addEventListener('change', restart);
restart();

