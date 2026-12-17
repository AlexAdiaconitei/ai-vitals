/* AI Vitals landing page — language switch, widget/screen switchers,
   ring meter, lightbox, copy buttons. No dependencies. */
(function () {
  'use strict';

  /* ── copy ───────────────────────────────────────────────────────── */
  var I18N = {
    en: {
      'skip': 'Skip to content',
      'nav.github': 'AI Vitals on GitHub',
      'nav.kofi': 'Support on Ko-fi',
      'nav.overview': 'Overview',
      'nav.layouts': 'Widget layouts',
      'nav.activity': 'Traffic light',
      'nav.screens': 'Screens',
      'nav.features': 'Features',
      'nav.privacy': 'Privacy',
      'nav.install': 'Download',
      'nav.about': 'About me',
      'rail.note': 'Uses the sign-ins already on your PC.',
      'topbar.version': 'latest',
      'topbar.version.live': '{version}',

      'hero.eyebrow': 'WINDOWS TRAY · LOCAL-FIRST',
      'hero.title': 'Your AI quotas, always in sight.',
      'hero.sub': 'Codex, Claude Code, Antigravity and Gemini quotas in an always-on-top Windows widget, a tray popup and a full dashboard. AI Vitals uses the sign-ins already on your PC. No account, no backend, no telemetry.',
      'hero.cta.code': 'Source on GitHub',
      'hero.cta.kofi': 'Support on Ko-fi',
      'hero.cta.x64': 'Download for Windows · x64',
      'hero.cta.arm64': 'ARM64',
      'hero.cta.notes': 'Release notes',
      'hero.foot': 'Windows 10 22H2 or Windows 11 · .exe installer, nothing else to set up.',
      'hero.foot.live': '{version} · Windows 10 22H2 or Windows 11 · .exe installer, nothing else to set up.',
      'hero.panel.label': 'Sample reading: Codex and Claude Code quota windows',
      'hero.panel.available': 'AVAILABLE',
      'hero.win.week': 'Week',
      'hero.win.5h': '5 hours',
      'hero.win.resets': 'RESETS IN',
      'hero.a11y.codexWeek': 'Codex, week window, 71 percent used',
      'hero.a11y.codex5h': 'Codex, 5-hour window, 38 percent used',
      'hero.a11y.claude5h': 'Claude Code, 5-hour window, 24 percent used',
      'hero.a11y.claudeWeek': 'Claude Code, week window, 62 percent used',

      'layouts.eyebrow': 'WIDGET',
      'layouts.title': 'Five layouts. Pick the one your desk has room for.',
      'layouts.lede': 'The widget stays on top. You can lock it, make it click-through, or let it hide at the screen edge until the pointer reaches it. Ctrl+Shift+U brings it back if it ends up on a monitor you unplugged. Switch layout here to see each one at its real size.',
      'layouts.tablist': 'Widget layout',
      'layouts.tab.rings': 'Rings',
      'layouts.tab.horizontal': 'Horizontal',
      'layouts.tab.vertical': 'Vertical',
      'layouts.tab.compacth': 'Compact horizontal',
      'layouts.tab.compactv': 'Compact vertical',
      'layouts.toggle': 'Show it on a desktop',
      'layouts.alt.rings': 'Activity-ring widget with Codex, Claude, Antigravity and Gemini',
      'layouts.alt.horizontal': 'Horizontal-bar widget with one bar and one reset countdown per quota window',
      'layouts.alt.vertical': 'Vertical-bar widget with one column of bars per provider',
      'layouts.alt.compacth': 'Compact horizontal strip with Codex and Claude on one row',
      'layouts.alt.compactv': 'Compact vertical strip with small Codex and Claude gauges',
      'layouts.alt.ctx': 'The widget floating over an illustrated code editor, showing its real footprint',
      'layouts.note.rings': 'Rings: one arc per quota window, longest outside, shortest inside. Up to four providers.',
      'layouts.note.horizontal': 'Horizontal bars: one row per quota window, with the time left until it resets.',
      'layouts.note.vertical': 'Vertical bars: 420 px tall, with provider icons instead of names.',
      'layouts.note.compacth': 'Compact horizontal: a single row, 46 px high. It gets wider with each provider you pin.',
      'layouts.note.compactv': 'Compact vertical: up to 106 px wide, made for a screen edge. Hidden, it leaves a 5 px strip.',
      'layouts.ctxnote': 'Real widget with sample data over an illustrated desktop, at the same scale.',
      'activity.eyebrow': 'TRAFFIC LIGHT',
      'activity.title': 'A second widget: what your agents are doing, right now.',
      'activity.lede': 'Green is waiting, yellow is thinking, red is a tool running, grey is no signal. Each light counts how long its turn has been going. One light per session, so several agents at once stay legible. It is opt-in per provider, lives only in memory, and never sees a prompt or a path.',
      'activity.tablist': 'Concurrent sessions',
      'activity.tab.single': 'One session',
      'activity.tab.grid': 'Three',
      'activity.tab.carousel': 'Five or more',
      'activity.alt.single': 'Traffic light with a single red light labelled ai-vitals, counting the running turn',
      'activity.alt.grid': 'Traffic light with three lights: two on the first row and one centred below',
      'activity.alt.carousel': 'Traffic light with four lights in a two by two grid and page dots underneath',
      'activity.note.single': 'One session: a single light, 108 px wide. The time under it is the turn now running.',
      'activity.note.grid': 'Three sessions: two on top, the odd one centred below. The number beside a light counts tools running in parallel.',
      'activity.note.carousel': 'Past four sessions the widget pages instead of growing: two by two, a new page every five seconds, held while the pointer rests on it.',

      'screens.eyebrow': 'TRAY AND DASHBOARD',
      'screens.title': 'One icon in the notification area does the whole job.',
      'screens.lede': 'Left click for status you can read in a second. Right click for widget, layout and appearance controls. Double click the widget for the full dashboard with history and export.',
      'screens.tablist': 'Screen',
      'screens.tab.dashboard': 'Dashboard',
      'screens.tab.quick': 'Quick status',
      'screens.tab.tray': 'Tray controls',
      'screens.zoom': 'Open the capture at full size',
      'screens.alt.dashboard': 'AI Vitals dashboard with Codex, Claude Code, Antigravity and Gemini quota cards',
      'screens.alt.quick': 'Quick status popup listing live quota windows',
      'screens.alt.tray': 'Tray popover with one tab per widget, showing the quota widget actions, layout and appearance controls',
      'screens.cap.dashboard': 'Summary, history by five-hour, daily or weekly quota, connections, widget preview, privacy and appearance. Shown in the dark theme with sample data.',
      'screens.cap.quick': 'Left click: live quota windows and widget shortcuts, without opening the dashboard.',
      'screens.cap.tray': 'Right click: one tab per widget. Show or hide, lock, hide at the edge, click-through, recover, move to another display, layout and theme. The traffic-light tab appears once an integration is enabled.',

      'features.eyebrow': 'WHAT IT DOES',
      'features.title': 'Built like an instrument, not a dashboard product.',
      'features.f1.t': 'Real provider data',
      'features.f1.d': 'Codex through its app server, Antigravity through its agy CLI, and Claude Code and Gemini through their own usage endpoints. It shows only what each provider publishes.',
      'features.f2.t': 'Honest freshness',
      'features.f2.d': 'Active, delayed, stale and expired readings are labelled as such. An absent value shows as waiting, never as 0%.',
      'features.f3.t': 'History and export',
      'features.f3.d': 'Local SQLite history with provider, date and quota-period filters. Export exactly what is on screen to CSV or JSON.',
      'features.f4.t': 'Stays out of the way',
      'features.f4.d': 'Lock the widget, make it click-through, hide it at a screen edge, snap it to any monitor, or bring it back with Ctrl+Shift+U.',
      'features.f5.t': 'English and Spanish',
      'features.f5.d': 'Both interfaces ship in the app, with light, dark and system themes and Windows high contrast.',
      'features.f6.t': 'Readable units',
      'features.f6.d': '45.7 s, 3 min 05 s, 1,180 tokens, 1.6628 USD. Numbers are formatted for people, not for logs.',

      'privacy.eyebrow': 'PRIVACY',
      'privacy.title': 'The interesting part is what never gets written down.',
      'privacy.no.t': 'NEVER STORED',
      'privacy.no.1': 'Prompts and responses',
      'privacy.no.2': 'Transcripts and conversation content',
      'privacy.no.3': 'Project paths and session titles',
      'privacy.no.4': 'Provider credentials',
      'privacy.no.5': 'Raw session identifiers',
      'privacy.no.6': 'Analytics of any kind',
      'privacy.yes.t': 'KEPT ON YOUR MACHINE',
      'privacy.yes.1': 'Quota windows and usage counters',
      'privacy.yes.2': 'Preferences, theme, language and widget position',
      'privacy.yes.3': 'Session identifiers, pseudonymized locally with HMAC',
      'privacy.note': 'No account and no backend. The app contacts your providers to read quotas and GitHub to check for new versions, which you can turn off. Raw provider payloads are discarded once the allowlisted fields are read.',

      'install.eyebrow': 'GET IT',
      'install.title': 'One installer, then it lives in the tray.',
      'install.lede': 'Windows 10 22H2 or Windows 11, and Codex, Claude Code, Antigravity or Gemini CLI signed in locally for live data. Pick the build that matches your CPU: x64 for most machines, ARM64 for Snapdragon and other Arm laptops.',
      'download.x64': 'AIVitalsApp-win-x64-Setup.exe',
      'download.arm64': 'AIVitalsApp-win-arm64-Setup.exe',
      'download.notes': 'Release notes',
      'download.meta': 'Always the newest published build',
      'download.meta.live': '{version} · x64 {x64} · ARM64 {arm64}',
      'install.source': 'PREFER TO BUILD IT YOURSELF? .NET SDK 9 AND TWO COMMANDS.',
      'install.s1': 'Clone',
      'install.s2': 'Run',
      'install.copy': 'Copy command',
      'install.copy.short': 'COPY',
      'install.copied': 'COPIED',
      'install.after': 'AI Vitals starts in the notification area. Left-click the tray icon for status, right-click for the widget and appearance controls.',

      'about.eyebrow': 'WHO BUILT THIS',
      'about.bio': 'Software engineer specialized in backend development with Java and Spring Boot, comfortable working with JavaScript and Python. I enjoy building personal projects to keep learning, with a growing interest in infrastructure.',
      'about.fact1': 'Backend Software Engineer',
      'about.fact2': 'Java, Spring Boot, JavaScript, Python',
      'about.fact3': 'Remote',

      'foot.left': 'AI Vitals · MIT License · Built with AI assistance through Codex and Claude Code.',
      'lightbox.close': 'Close'
    },

    es: {
      'skip': 'Ir al contenido',
      'nav.github': 'AI Vitals en GitHub',
      'nav.kofi': 'Apoyar en Ko-fi',
      'nav.overview': 'Resumen',
      'nav.layouts': 'Widgets',
      'nav.activity': 'Semáforo',
      'nav.screens': 'Pantallas',
      'nav.features': 'Funciones',
      'nav.privacy': 'Privacidad',
      'nav.install': 'Descargar',
      'nav.about': 'Sobre mí',
      'rail.note': 'Usa las sesiones que ya tienes en tu equipo.',
      'topbar.version': 'última',
      'topbar.version.live': '{version}',

      'hero.eyebrow': 'BANDEJA DE WINDOWS · LOCAL',
      'hero.title': 'Tus cuotas de IA, siempre a la vista.',
      'hero.sub': 'Las cuotas de Codex, Claude Code, Antigravity y Gemini en un widget de Windows siempre visible, una ventana en la bandeja y un panel completo. AI Vitals usa las sesiones que ya tienes en tu equipo. Sin cuenta, sin servidor y sin telemetría.',
      'hero.cta.code': 'Código en GitHub',
      'hero.cta.kofi': 'Apoyar en Ko-fi',
      'hero.cta.x64': 'Descargar para Windows · x64',
      'hero.cta.arm64': 'ARM64',
      'hero.cta.notes': 'Notas de la versión',
      'hero.foot': 'Windows 10 22H2 o Windows 11 · instalador .exe, nada más que configurar.',
      'hero.foot.live': '{version} · Windows 10 22H2 o Windows 11 · instalador .exe, nada más que configurar.',
      'hero.panel.label': 'Lectura de ejemplo: ventanas de cuota de Codex y Claude Code',
      'hero.panel.available': 'DISPONIBLE',
      'hero.win.week': 'Semana',
      'hero.win.5h': '5 horas',
      'hero.win.resets': 'SE REINICIA EN',
      'hero.a11y.codexWeek': 'Codex, ventana semanal, 71 por ciento consumido',
      'hero.a11y.codex5h': 'Codex, ventana de 5 horas, 38 por ciento consumido',
      'hero.a11y.claude5h': 'Claude Code, ventana de 5 horas, 24 por ciento consumido',
      'hero.a11y.claudeWeek': 'Claude Code, ventana semanal, 62 por ciento consumido',

      'layouts.eyebrow': 'WIDGET',
      'layouts.title': 'Cinco formatos. Elige el que te quepa en pantalla.',
      'layouts.lede': 'El widget se mantiene encima. Puedes fijarlo, volverlo transparente al clic o dejar que se esconda en el borde hasta que acerques el puntero. Ctrl+Mayús+U lo recupera si se queda en un monitor que ya no está. Cambia de formato aquí para ver cada uno a tamaño real.',
      'layouts.tablist': 'Formato del widget',
      'layouts.tab.rings': 'Anillos',
      'layouts.tab.horizontal': 'Horizontal',
      'layouts.tab.vertical': 'Vertical',
      'layouts.tab.compacth': 'Compacto horizontal',
      'layouts.tab.compactv': 'Compacto vertical',
      'layouts.toggle': 'Verlo sobre un escritorio',
      'layouts.alt.rings': 'Widget de anillos con Codex, Claude, Antigravity y Gemini',
      'layouts.alt.horizontal': 'Widget de barras horizontales, con una barra y una cuenta atrás por ventana de cuota',
      'layouts.alt.vertical': 'Widget de barras verticales, con una columna por proveedor',
      'layouts.alt.compacth': 'Tira compacta horizontal con Codex y Claude en una fila',
      'layouts.alt.compactv': 'Tira compacta vertical con medidores pequeños de Codex y Claude',
      'layouts.alt.ctx': 'El widget sobre un editor de código ilustrado, para ver el espacio que ocupa',
      'layouts.note.rings': 'Anillos: un arco por ventana de cuota, la más larga fuera y la más corta dentro. Hasta cuatro proveedores.',
      'layouts.note.horizontal': 'Barras horizontales: una fila por ventana de cuota, con el tiempo que falta para el reinicio.',
      'layouts.note.vertical': 'Barras verticales: 420 px de alto, con iconos en lugar de nombres.',
      'layouts.note.compacth': 'Compacto horizontal: una sola fila de 46 px de alto. Se ensancha con cada proveedor que fijas.',
      'layouts.note.compactv': 'Compacto vertical: hasta 106 px de ancho, pensado para el borde de la pantalla. Escondido, deja una tira de 5 px.',
      'layouts.ctxnote': 'Widget real con datos de ejemplo sobre un escritorio ilustrado, a la misma escala.',
      'activity.eyebrow': 'SEMÁFORO',
      'activity.title': 'Un segundo widget: qué están haciendo tus agentes ahora mismo.',
      'activity.lede': 'Verde es en espera, amarillo procesando, rojo una herramienta en marcha y gris sin señal. Cada semáforo cronometra lo que lleva su turno. Un semáforo por sesión, para que varios agentes a la vez se sigan leyendo. Se activa por proveedor, vive solo en memoria y nunca ve un prompt ni una ruta.',
      'activity.tablist': 'Sesiones simultáneas',
      'activity.tab.single': 'Una sesión',
      'activity.tab.grid': 'Tres',
      'activity.tab.carousel': 'Cinco o más',
      'activity.alt.single': 'Semáforo con una sola luz roja etiquetada ai-vitals, cronometrando el turno en curso',
      'activity.alt.grid': 'Semáforo con tres luces: dos en la primera fila y una centrada debajo',
      'activity.alt.carousel': 'Semáforo con cuatro luces en dos por dos y puntos de página debajo',
      'activity.note.single': 'Una sesión: una sola luz, de 108 px de ancho. El tiempo de debajo es el turno en curso.',
      'activity.note.grid': 'Tres sesiones: dos arriba y la impar centrada debajo. El número junto a una luz cuenta las herramientas en paralelo.',
      'activity.note.carousel': 'A partir de cuatro sesiones el widget pagina en vez de crecer: dos por dos, una página cada cinco segundos, y se detiene mientras el puntero está encima.',

      'screens.eyebrow': 'BANDEJA Y PANEL',
      'screens.title': 'Un icono en la bandeja hace todo el trabajo.',
      'screens.lede': 'Clic izquierdo para ver el estado de un vistazo. Clic derecho para el widget, el formato y la apariencia. Doble clic en el widget para abrir el panel completo con historial y exportación.',
      'screens.tablist': 'Pantalla',
      'screens.tab.dashboard': 'Panel',
      'screens.tab.quick': 'Estado rápido',
      'screens.tab.tray': 'Menú de bandeja',
      'screens.zoom': 'Abrir la captura a tamaño completo',
      'screens.alt.dashboard': 'Panel de AI Vitals con las tarjetas de cuota de Codex, Claude Code, Antigravity y Gemini',
      'screens.alt.quick': 'Ventana de estado rápido con las ventanas de cuota activas',
      'screens.alt.tray': 'Menú de bandeja con una pestaña por widget, mostrando acciones del widget de cuotas, formato y apariencia',
      'screens.cap.dashboard': 'Resumen, historial por cuota de cinco horas, diaria o semanal, conexiones, vista previa del widget, privacidad y apariencia. Con el tema oscuro y datos de ejemplo.',
      'screens.cap.quick': 'Clic izquierdo: cuotas en vivo y accesos del widget, sin abrir el panel.',
      'screens.cap.tray': 'Clic derecho: una pestaña por widget. Mostrar u ocultar, fijar, esconder en el borde, clic pasante, recuperar, mover de pantalla, formato y tema. La pestaña del semáforo aparece al activar una integración.',

      'features.eyebrow': 'QUÉ HACE',
      'features.title': 'Hecho como un instrumento, no como un producto de dashboards.',
      'features.f1.t': 'Datos reales del proveedor',
      'features.f1.d': 'Codex a través de su app server, Antigravity con su CLI agy, y Claude Code y Gemini con sus propios endpoints de uso. Muestra solo lo que cada proveedor publica.',
      'features.f2.t': 'Frescura honesta',
      'features.f2.d': 'Las lecturas activas, retrasadas, obsoletas y caducadas se etiquetan como tales. Un valor ausente aparece como pendiente, nunca como 0%.',
      'features.f3.t': 'Historial y exportación',
      'features.f3.d': 'Historial local en SQLite con filtros por proveedor, fecha y periodo de cuota. Exporta a CSV o JSON justo lo que estás viendo.',
      'features.f4.t': 'No molesta',
      'features.f4.d': 'Fija el widget, hazlo pasante al clic, escóndelo en un borde, colócalo en cualquier monitor o recupéralo con Ctrl+Mayús+U.',
      'features.f5.t': 'Español e inglés',
      'features.f5.d': 'Las dos interfaces vienen incluidas, con temas claro, oscuro y del sistema, y alto contraste de Windows.',
      'features.f6.t': 'Unidades legibles',
      'features.f6.d': '45,7 s, 3 min 05 s, 1.180 tokens, 1,6628 USD. Los números están formateados para personas, no para logs.',

      'privacy.eyebrow': 'PRIVACIDAD',
      'privacy.title': 'Lo interesante es lo que nunca se guarda.',
      'privacy.no.t': 'NUNCA SE GUARDA',
      'privacy.no.1': 'Prompts ni respuestas',
      'privacy.no.2': 'Transcripciones ni contenido de conversaciones',
      'privacy.no.3': 'Rutas de proyectos ni títulos de sesión',
      'privacy.no.4': 'Credenciales de los proveedores',
      'privacy.no.5': 'Identificadores de sesión en bruto',
      'privacy.no.6': 'Analítica de ningún tipo',
      'privacy.yes.t': 'SE QUEDA EN TU EQUIPO',
      'privacy.yes.1': 'Ventanas de cuota y contadores de uso',
      'privacy.yes.2': 'Preferencias, tema, idioma y posición del widget',
      'privacy.yes.3': 'Identificadores de sesión, seudonimizados en local con HMAC',
      'privacy.note': 'Sin cuenta y sin servidor. La aplicación contacta con tus proveedores para leer las cuotas y con GitHub para buscar versiones nuevas, algo que puedes desactivar. Las respuestas del proveedor se descartan en cuanto se leen los campos permitidos.',

      'install.eyebrow': 'DESCARGAR',
      'install.title': 'Un instalador y ya vive en la bandeja.',
      'install.lede': 'Windows 10 22H2 o Windows 11, y Codex, Claude Code, Antigravity o Gemini CLI con sesión iniciada en local para ver datos en vivo. Elige la versión de tu procesador: x64 para la mayoría de equipos y ARM64 para portátiles Snapdragon y otros Arm.',
      'download.x64': 'AIVitalsApp-win-x64-Setup.exe',
      'download.arm64': 'AIVitalsApp-win-arm64-Setup.exe',
      'download.notes': 'Notas de la versión',
      'download.meta': 'Siempre la última build publicada',
      'download.meta.live': '{version} · x64 {x64} · ARM64 {arm64}',
      'install.source': '¿PREFIERES COMPILARLO TÚ? .NET SDK 9 Y DOS COMANDOS.',
      'install.s1': 'Clonar',
      'install.s2': 'Ejecutar',
      'install.copy': 'Copiar comando',
      'install.copy.short': 'COPIAR',
      'install.copied': 'COPIADO',
      'install.after': 'AI Vitals arranca en la bandeja del sistema. Clic izquierdo en el icono para ver el estado y clic derecho para el widget y la apariencia.',

      'about.eyebrow': 'QUIÉN LO HA HECHO',
      'about.bio': 'Software engineer especializado en backend con Java y Spring Boot, con soltura en JavaScript y Python. Disfruto creando proyectos personales para seguir aprendiendo, con un interés creciente en el mundo de la infraestructura.',
      'about.fact1': 'Backend Software Engineer',
      'about.fact2': 'Java, Spring Boot, JavaScript, Python',
      'about.fact3': 'Remoto',

      'foot.left': 'AI Vitals · Licencia MIT · Desarrollado con asistencia de IA a través de Codex y Claude Code.',
      'lightbox.close': 'Cerrar'
    }
  };

  var $ = function (s, r) { return (r || document).querySelector(s); };
  var $$ = function (s, r) { return Array.prototype.slice.call((r || document).querySelectorAll(s)); };

  /* ── language ───────────────────────────────────────────────────── */
  var lang = 'en';
  try {
    var stored = localStorage.getItem('aivitals.lang');
    if (stored === 'es' || stored === 'en') { lang = stored; }
  } catch (e) { /* storage unavailable */ }

  /* ── release facts ──────────────────────────────────────────────────
     The download links are version-less on purpose: /releases/latest/
     resolves to whatever is newest, so they never need editing. The tag
     and the file sizes beside them would go stale, so they are read once
     from the GitHub release API and substituted into the copy. Until
     that answers — offline, rate-limited, blocked — elements fall back to
     their plain data-i18n key, and the page claims no version it cannot
     back up. Once it answers, the data-i18n-live key takes over. */
  var RELEASE = { version: '', x64: '', arm64: '' };
  var haveRelease = false;

  function t(key) {
    var pack = I18N[lang] || I18N.en;
    var copy = pack[key] !== undefined ? pack[key] : (I18N.en[key] || '');
    return copy.indexOf('{') < 0 ? copy : copy.replace(/\{(\w+)\}/g, function (_, name) {
      return RELEASE[name] || '';
    });
  }

  /* a live line is only worth showing when every fact in it arrived */
  function resolvable(key) {
    var copy = (I18N.en[key] || '');
    var slots = copy.match(/\{(\w+)\}/g) || [];
    return slots.every(function (slot) { return !!RELEASE[slot.slice(1, -1)]; });
  }

  function applyLanguage() {
    document.documentElement.lang = lang;
    document.documentElement.setAttribute('data-lang', lang);

    $$('[data-i18n]').forEach(function (el) {
      var live = haveRelease ? el.getAttribute('data-i18n-live') : null;
      el.textContent = t(live && resolvable(live) ? live : el.getAttribute('data-i18n'));
    });
    $$('[data-i18n-label]').forEach(function (el) { el.setAttribute('aria-label', t(el.getAttribute('data-i18n-label'))); });
    $$('[data-i18n-alt]').forEach(function (el) { el.alt = t(el.getAttribute('data-i18n-alt')); });

    $$('[data-lang-set]').forEach(function (btn) {
      var on = btn.getAttribute('data-lang-set') === lang;
      btn.classList.toggle('is-on', on);
      btn.setAttribute('aria-pressed', on ? 'true' : 'false');
    });

    syncStageNote();
  }

  $$('[data-lang-set]').forEach(function (btn) {
    btn.addEventListener('click', function () {
      lang = btn.getAttribute('data-lang-set');
      try { localStorage.setItem('aivitals.lang', lang); } catch (e) { /* ignore */ }
      applyLanguage();
    });
  });

  var reduced = window.matchMedia('(prefers-reduced-motion: reduce)').matches;

  /* ── hero panel ─────────────────────────────────────────────────────
     Percentages are the sample values shown in the captures. The
     countdowns run against invented reset schedules of the same length
     as the real windows. */
  var HOUR = 3600000;
  var WINDOWS = {
    'codex-5h':    { reset: new Date(2025, 7, 5, 21, 35, 0), span: 5 * HOUR },
    'codex-week':  { reset: new Date(2025, 7, 9, 18, 54, 0), span: 7 * 24 * HOUR },
    'claude-5h':   { reset: new Date(2025, 7, 5, 23, 19, 0), span: 5 * HOUR },
    'claude-week': { reset: new Date(2025, 7, 6, 11, 59, 0), span: 7 * 24 * HOUR }
  };

  function nextReset(win, now) {
    var base = win.reset.getTime();
    var steps = Math.ceil((now - base) / win.span);
    if (steps < 1) { steps = 1; }
    return base + steps * win.span;
  }

  function clockText(ms) {
    var s = Math.max(0, Math.round(ms / 1000));
    var d = Math.floor(s / 86400); s -= d * 86400;
    var h = Math.floor(s / 3600); s -= h * 3600;
    var m = Math.floor(s / 60); s -= m * 60;
    var pad = function (n) { return n < 10 ? '0' + n : '' + n; };
    return (d ? d + 'd ' : '') + pad(h) + ':' + pad(m) + ':' + pad(s);
  }

  var panelTargets = $$('[data-window]');

  function tickPanel() {
    var now = Date.now();
    var cache = {};
    panelTargets.forEach(function (el) {
      var key = el.getAttribute('data-window');
      var win = WINDOWS[key];
      if (!win) { return; }
      if (cache[key] === undefined) { cache[key] = nextReset(win, now) - now; }
      el.textContent = clockText(cache[key]);
    });
  }

  if (panelTargets.length) {
    tickPanel();
    setInterval(tickPanel, 1000);
  }

  /* fill the meters once, from 0, so the panel reads as a live instrument */
  function fillMeters() {
    $$('[data-fill]').forEach(function (el) { el.style.width = el.getAttribute('data-fill') + '%'; });
  }
  if (reduced) { fillMeters(); } else { setTimeout(fillMeters, 220); }

  /* the rail rings draw themselves clockwise from twelve, like the widget's
     own arcs. Circumference comes from the radius, so the geometry stays
     correct if the ring sizes ever change. */
  $$('.rings__arc').forEach(function (arc) {
    var circumference = 2 * Math.PI * parseFloat(arc.getAttribute('r'));
    var value = Math.min(100, Math.max(0, parseFloat(arc.getAttribute('data-arc')) || 0));
    arc.style.strokeDasharray = circumference.toFixed(2);
    arc.style.strokeDashoffset = circumference.toFixed(2);
    var draw = function () { arc.style.strokeDashoffset = (circumference * (1 - value / 100)).toFixed(2); };
    if (reduced) { draw(); } else { setTimeout(draw, 260); }
  });

  /* count the figures up once, in step with the meters */
  $$('[data-count]').forEach(function (el) {
    var target = parseInt(el.getAttribute('data-count'), 10);
    if (reduced) { el.textContent = target + '%'; return; }
    var start = null;
    el.textContent = '0%';
    function step(ts) {
      if (start === null) { start = ts; }
      var p = Math.min((ts - start) / 1400, 1);
      var eased = 1 - Math.pow(1 - p, 3);
      el.textContent = Math.round(target * eased) + '%';
      if (p < 1) { requestAnimationFrame(step); }
    }
    setTimeout(function () { requestAnimationFrame(step); }, 220);
  });

  /* ── widget layout switcher ─────────────────────────────────────── */
  var LAYOUTS = {
    rings: { shot: 'panel-rings', ctx: 'assets/img/widget-rings-cartoon.png', dims: '274 × 294 px' },
    horizontal: { shot: 'panel-horizontal', ctx: 'assets/img/widget-horizontal-cartoon.png', dims: '584 × 210 px' },
    vertical: { shot: 'panel-vertical', ctx: 'assets/img/widget-vertical-cartoon.png', dims: '370 × 420 px' },
    compacth: { shot: 'panel-compacth', ctx: 'assets/img/widget-compact-horizontal-cartoon.png', dims: '523 × 46 px' },
    compactv: { shot: 'panel-compactv', ctx: 'assets/img/widget-compact-vertical-cartoon.png', dims: '106 × 236 px' }
  };

  var current = 'rings';
  var ctxToggle = $('#ctxToggle');
  var ctxPanel = $('#panel-ctx');
  var ctxImage = $('#ctxImage');
  var stageDims = $('#stageDims');
  var stageNote = $('#stageNote');

  function syncStageNote() {
    if (!stageNote) { return; }
    var onDesk = ctxToggle && ctxToggle.checked;
    var key = onDesk ? 'layouts.ctxnote' : 'layouts.note.' + current;
    stageNote.setAttribute('data-i18n', key);
    stageNote.textContent = t(key);
  }

  function renderStage() {
    var onDesk = ctxToggle && ctxToggle.checked;
    Object.keys(LAYOUTS).forEach(function (key) {
      var panel = document.getElementById(LAYOUTS[key].shot);
      if (!panel) { return; }
      var show = !onDesk && key === current;
      panel.hidden = !show;
      panel.classList.toggle('is-hidden', !show);
    });
    if (ctxPanel) {
      ctxPanel.hidden = !onDesk;
      ctxPanel.classList.toggle('is-hidden', !onDesk);
      if (onDesk && ctxImage) { ctxImage.src = LAYOUTS[current].ctx; }
    }
    if (stageDims) { stageDims.textContent = LAYOUTS[current].dims; }
    syncStageNote();
  }

  var layoutTabs = $$('[data-layout]');
  function selectLayout(key, focus) {
    current = key;
    layoutTabs.forEach(function (tab) {
      var on = tab.getAttribute('data-layout') === key;
      tab.setAttribute('aria-selected', on ? 'true' : 'false');
      tab.tabIndex = on ? 0 : -1;
      if (on && focus) { tab.focus(); }
    });
    renderStage();
  }

  layoutTabs.forEach(function (tab) {
    tab.addEventListener('click', function () { selectLayout(tab.getAttribute('data-layout'), false); });
  });

  if (ctxToggle) { ctxToggle.addEventListener('change', renderStage); }

  /* ── activity traffic light switcher ────────────────────────────── */
  var ACTIVITY = {
    single: { shot: 'panel-single', dims: '108 × 161 px' },
    grid: { shot: 'panel-grid', dims: '178 × 271 px' },
    carousel: { shot: 'panel-carousel', dims: '178 × 287 px' }
  };

  var activityCurrent = 'single';
  var activityDims = $('#activityDims');
  var activityNote = $('#activityNote');

  function renderActivity() {
    Object.keys(ACTIVITY).forEach(function (key) {
      var panel = document.getElementById(ACTIVITY[key].shot);
      if (!panel) { return; }
      var show = key === activityCurrent;
      panel.hidden = !show;
      panel.classList.toggle('is-hidden', !show);
    });
    if (activityDims) { activityDims.textContent = ACTIVITY[activityCurrent].dims; }
    if (activityNote) {
      var key = 'activity.note.' + activityCurrent;
      activityNote.setAttribute('data-i18n', key);
      activityNote.textContent = t(key);
    }
  }

  var activityTabs = $$('[data-activity]');
  function selectActivity(key, focus) {
    activityCurrent = key;
    activityTabs.forEach(function (tab) {
      var on = tab.getAttribute('data-activity') === key;
      tab.setAttribute('aria-selected', on ? 'true' : 'false');
      tab.tabIndex = on ? 0 : -1;
      if (on && focus) { tab.focus(); }
    });
    renderActivity();
  }

  activityTabs.forEach(function (tab) {
    tab.addEventListener('click', function () { selectActivity(tab.getAttribute('data-activity'), false); });
  });

  /* ── screen switcher ────────────────────────────────────────────── */
  var screenTabs = $$('[data-screen]');
  function selectScreen(key, focus) {
    screenTabs.forEach(function (tab) {
      var on = tab.getAttribute('data-screen') === key;
      tab.setAttribute('aria-selected', on ? 'true' : 'false');
      tab.tabIndex = on ? 0 : -1;
      if (on && focus) { tab.focus(); }
      var panel = document.getElementById(tab.getAttribute('aria-controls'));
      if (panel) {
        panel.hidden = !on;
        panel.classList.toggle('is-hidden', !on);
      }
    });
  }
  screenTabs.forEach(function (tab) {
    tab.addEventListener('click', function () { selectScreen(tab.getAttribute('data-screen'), false); });
  });

  /* arrow-key navigation for every tablist */
  $$('[role="tablist"]').forEach(function (list) {
    list.addEventListener('keydown', function (event) {
      if (event.key !== 'ArrowRight' && event.key !== 'ArrowLeft' && event.key !== 'Home' && event.key !== 'End') { return; }
      var tabs = $$('[role="tab"]', list);
      var index = tabs.indexOf(document.activeElement);
      if (index < 0) { return; }
      event.preventDefault();
      var next = index;
      if (event.key === 'ArrowRight') { next = (index + 1) % tabs.length; }
      if (event.key === 'ArrowLeft') { next = (index - 1 + tabs.length) % tabs.length; }
      if (event.key === 'Home') { next = 0; }
      if (event.key === 'End') { next = tabs.length - 1; }
      var target = tabs[next];
      if (target.hasAttribute('data-layout')) { selectLayout(target.getAttribute('data-layout'), true); }
      else if (target.hasAttribute('data-activity')) { selectActivity(target.getAttribute('data-activity'), true); }
      else { selectScreen(target.getAttribute('data-screen'), true); }
    });
  });

  /* ── lightbox ───────────────────────────────────────────────────── */
  var lightbox = $('#lightbox');
  var lightboxImage = $('#lightboxImage');
  if (lightbox && typeof lightbox.showModal === 'function') {
    $$('[data-zoom]').forEach(function (btn) {
      btn.addEventListener('click', function () {
        var img = $('img', btn);
        lightboxImage.src = btn.getAttribute('data-zoom');
        lightboxImage.alt = img ? img.alt : '';
        lightbox.showModal();
      });
    });
    $('.lightbox__close').addEventListener('click', function () { lightbox.close(); });
    lightbox.addEventListener('click', function (event) {
      if (event.target === lightbox) { lightbox.close(); }
    });
  }

  /* ── copy buttons ───────────────────────────────────────────────── */
  $$('[data-copy]').forEach(function (btn) {
    btn.addEventListener('click', function () {
      var text = btn.getAttribute('data-copy');
      var label = $('span', btn);
      var done = function () {
        btn.classList.add('is-done');
        if (label) { label.textContent = t('install.copied'); }
        setTimeout(function () {
          btn.classList.remove('is-done');
          if (label) { label.textContent = t('install.copy.short'); }
        }, 1600);
      };
      if (navigator.clipboard && navigator.clipboard.writeText) {
        navigator.clipboard.writeText(text).then(done, function () { /* denied */ });
      }
    });
  });

  /* ── portrait fallback to initials ──────────────────────────────── */
  var photo = $('#aboutPhoto');
  if (photo) {
    var fallback = function () { photo.parentElement.classList.add('is-fallback'); };
    photo.addEventListener('error', fallback);
    if (photo.complete && photo.naturalWidth === 0) { fallback(); }
  }

  /* ── rail scrollspy + reveal ────────────────────────────────────── */
  var railItems = $$('.rail__item');
  var sections = railItems.map(function (item) { return document.querySelector(item.getAttribute('href')); }).filter(Boolean);

  if ('IntersectionObserver' in window && sections.length) {
    var spy = new IntersectionObserver(function (entries) {
      entries.forEach(function (entry) {
        if (!entry.isIntersecting) { return; }
        var at = -1;
        railItems.forEach(function (item, index) {
          var on = item.getAttribute('href') === '#' + entry.target.id;
          if (on) { at = index; }
          item.classList.toggle('is-current', on);
        });
        /* stations already passed read as spent, the way a filled window does */
        railItems.forEach(function (item, index) {
          item.classList.toggle('is-past', at > -1 && index < at);
        });
      });
    }, { rootMargin: '-45% 0px -50% 0px' });
    sections.forEach(function (section) { spy.observe(section); });
  }

  /* the rail track reads like a quota window: the fill is how much of the
     page has been read, the hairline is where you stand inside it */
  var gauge = $('.rail__gauge');
  if (gauge) {
    var queued = false;
    var syncGauge = function () {
      queued = false;
      var doc = document.documentElement;
      var travel = doc.scrollHeight - window.innerHeight;
      var read = travel > 0 ? Math.min(1, Math.max(0, window.pageYOffset / travel)) : 0;
      gauge.style.setProperty('--rail-progress', (read * 100).toFixed(2) + '%');
    };
    window.addEventListener('scroll', function () {
      if (queued) { return; }
      queued = true;
      requestAnimationFrame(syncGauge);
    }, { passive: true });
    window.addEventListener('resize', syncGauge);
    syncGauge();
  }

  if ('IntersectionObserver' in window && !reduced) {
    var revealables = $$('.section__head, .cards, .stage, .screens, .privacy, .steps, .about');
    revealables.forEach(function (el) { el.classList.add('reveal'); });
    var revealer = new IntersectionObserver(function (entries) {
      entries.forEach(function (entry) {
        if (entry.isIntersecting) {
          entry.target.classList.add('is-in');
          revealer.unobserve(entry.target);
        }
      });
    }, { rootMargin: '0px 0px -8% 0px' });
    revealables.forEach(function (el) { revealer.observe(el); });
  }

  /* one read of the release feed, no key, no user data, no retry */
  function megabytes(bytes) {
    return (bytes / 1048576).toFixed(0) + ' MB';
  }

  function loadRelease() {
    if (!window.fetch) { return; }
    fetch('https://api.github.com/repos/AlexAdiaconitei/ai-vitals/releases/latest', {
      headers: { Accept: 'application/vnd.github+json' }
    }).then(function (response) {
      return response.ok ? response.json() : Promise.reject(response.status);
    }).then(function (data) {
      if (!data || !data.tag_name) { return; }
      RELEASE.version = data.tag_name;
      (data.assets || []).forEach(function (asset) {
        if (asset.name === 'AIVitalsApp-win-x64-Setup.exe') { RELEASE.x64 = megabytes(asset.size); }
        if (asset.name === 'AIVitalsApp-win-arm64-Setup.exe') { RELEASE.arm64 = megabytes(asset.size); }
      });
      haveRelease = true;
      applyLanguage();
    }).catch(function () { /* keep the version-less copy */ });
  }

  applyLanguage();
  renderStage();
  loadRelease();
})();
