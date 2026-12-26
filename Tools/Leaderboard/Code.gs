/**
 * AI Takeover: the leaderboard and the developer statistics, in one Google Sheet.
 *
 * Setup (once, signed in to the studio's Google account):
 *  1. Create a blank Google Sheet named "AI Takeover Stats".
 *  2. Extensions > Apps Script. Replace everything in Code.gs with this file. Save.
 *  3. In the function list at the top pick "setup" and press Run. Allow access
 *     (Advanced > Go to the project: it's your own script). This makes the tabs and the Dashboard.
 *  4. Deploy > New deployment > type: Web app. Execute as: Me. Who has access: Anyone. Deploy.
 *  5. Copy the Web app URL into the game (the "Online" object > Server Url in the Main scene).
 * After changing this script: Deploy > Manage deployments > edit (pencil) > Version: New version > Deploy,
 * so the same URL keeps working.
 *
 * Tabs: Players (one row per browser: username and best scores), Snapshots (one row a minute per player),
 * Events (what happened), Dashboard (summaries and charts).
 * The game can't keep a secret, so this script checks what it's sent: names, numbers and how often.
 */

var BOARDS = ['mined', 'kills', 'typing', 'streak', 'multiplier'];
// Values above these aren't believable and are ignored.
var LIMITS = { mined: 1e300, kills: 1e7, typing: 1500, streak: 1e6, multiplier: 1e6 };
var PLAYER_COLS = ['player', 'name', 'joined', 'platform', 'updated',
  'mined', 'minedText', 'kills', 'killsText', 'typing', 'typingText', 'streak', 'streakText', 'multiplier', 'multiplierText'];
var SNAP_COLS = ['received', 'player', 'session', 'platform', 'version', 'at', 'play', 'totalPlay', 'sessions',
  'current', 'total', 'perSecond', 'perClick', 'spent', 'spentSince', 'stolen', 'stolenSince', 'kills', 'streak',
  'bestStreak', 'typing', 'multiplier', 'dataBoost', 'research', 'researchLeft', 'pigeons', 'upgrades'];
var EVENT_COLS = ['received', 'player', 'session', 'at', 'play', 'type', 'detail', 'value', 'value2'];
var MAX_EVENTS = 400;

function setup() {
  var players = sheet_('Players', PLAYER_COLS);
  var snaps = sheet_('Snapshots', SNAP_COLS);
  var events = sheet_('Events', EVENT_COLS);
  makeDashboard_();
  var first = SpreadsheetApp.getActive().getSheetByName('Sheet1');
  if (first && first.getLastRow() === 0 && SpreadsheetApp.getActive().getSheets().length > 1) SpreadsheetApp.getActive().deleteSheet(first);
  return 'Ready: ' + [players.getName(), snaps.getName(), events.getName(), 'Dashboard'].join(', ');
}

function sheet_(name, cols) {
  var book = SpreadsheetApp.getActive();
  var sheet = book.getSheetByName(name) || book.insertSheet(name);
  if (sheet.getLastRow() === 0) {
    sheet.appendRow(cols);
    sheet.setFrozenRows(1);
    sheet.getRange(1, 1, 1, cols.length).setFontWeight('bold');
  }
  return sheet;
}

// ---- Requests --------------------------------------------------------------------------------------------

function doGet(e) {
  var p = (e && e.parameter) || {};
  try {
    if (p.action === 'top') return json_(top_(p));
    return json_({ ok: true, error: '', name: 'AI Takeover' });
  } catch (err) {
    return json_({ ok: false, error: 'server' });
  }
}

function doPost(e) {
  var data;
  try { data = JSON.parse(e.postData.contents); } catch (err) { return json_({ ok: false, error: 'bad_request' }); }
  var player = cleanId_(data.player);
  if (!player) return json_({ ok: false, error: 'bad_request' });
  try {
    if (data.action === 'stats') {
      if (tooSoon_(player, 'stats', 15)) return json_({ ok: false, error: 'too_soon' });
      return json_(stats_(player, data));
    }
    if (data.action === 'scores') {
      if (tooSoon_(player, 'scores', 8)) return json_({ ok: false, error: 'too_soon' });
      return json_(scores_(player, data));
    }
    if (data.action === 'join') {
      if (tooSoon_(player, 'join', 3)) return json_({ ok: false, error: 'too_soon' });
      return json_(join_(player, data));
    }
  } catch (err) {
    return json_({ ok: false, error: 'server' });
  }
  return json_({ ok: false, error: 'bad_request' });
}

function json_(obj) {
  return ContentService.createTextOutput(JSON.stringify(obj)).setMimeType(ContentService.MimeType.JSON);
}

// At most one of each kind per player every few seconds.
function tooSoon_(player, kind, seconds) {
  var cache = CacheService.getScriptCache();
  var key = kind + ':' + player;
  if (cache.get(key)) return true;
  cache.put(key, '1', seconds);
  return false;
}

function cleanId_(id) {
  id = String(id || '');
  return /^[a-f0-9]{32}$/.test(id) ? id : '';
}

// Text as plain text: no formulas (a leading + - @ would make one).
function cleanText_(text, max) {
  var t = String(text == null ? '' : text).replace(/[\u0000-\u001f<>=]/g, '').substring(0, max);
  return /^[+\-@]/.test(t) ? "'" + t : t;
}

function num_(v, limit) {
  var n = Number(v);
  if (!isFinite(n) || n < 0) return 0;
  return n > limit ? 0 : n;
}

// ---- Statistics ------------------------------------------------------------------------------------------

function stats_(player, data) {
  var now = new Date();
  var s = data.snapshot || {};
  var session = cleanText_(data.session, 20), platform = cleanText_(data.platform, 40), version = cleanText_(data.version, 20);
  if (s && s.at) {
    var row = [now, player, session, platform, version];
    for (var i = 5; i < SNAP_COLS.length; i++) {
      var key = SNAP_COLS[i], v = s[key];
      row.push(typeof v === 'number' ? (isFinite(v) ? v : 0) : cleanText_(v, 2000));
    }
    sheet_('Snapshots', SNAP_COLS).appendRow(row);
  }
  var events = (data.events || []).slice(0, MAX_EVENTS);
  if (events.length > 0) {
    var rows = events.map(function (ev) {
      return [now, player, session, cleanText_(ev.at, 40), Number(ev.play) || 0, cleanText_(ev.type, 40),
              cleanText_(ev.detail, 200), Number(ev.value) || 0, Number(ev.value2) || 0];
    });
    var sheet = sheet_('Events', EVENT_COLS);
    sheet.getRange(sheet.getLastRow() + 1, 1, rows.length, EVENT_COLS.length).setValues(rows);
  }
  return { ok: true, error: '' };
}

// ---- Leaderboard -----------------------------------------------------------------------------------------

function findPlayer_(sheet, player) {
  if (sheet.getLastRow() < 2) return 0;
  var cell = sheet.getRange(2, 1, sheet.getLastRow() - 1, 1).createTextFinder(player).matchEntireCell(true).findNext();
  return cell ? cell.getRow() : 0;
}

// Keeps the best of each score.
function scores_(player, data) {
  var lock = LockService.getScriptLock();
  lock.waitLock(10000);
  try {
    var sheet = sheet_('Players', PLAYER_COLS);
    var rowIndex = findPlayer_(sheet, player);
    var row;
    if (rowIndex) row = sheet.getRange(rowIndex, 1, 1, PLAYER_COLS.length).getValues()[0];
    else row = PLAYER_COLS.map(function () { return ''; });
    row[0] = player;
    row[3] = cleanText_(data.platform, 40);
    row[4] = new Date();
    BOARDS.forEach(function (board) {
      var col = PLAYER_COLS.indexOf(board);
      var value = num_(data[board], LIMITS[board]);
      if (value > (Number(row[col]) || 0)) {
        row[col] = value;
        row[col + 1] = cleanText_(data[board + 'Text'], 40);
      } else if (row[col] === '') {
        row[col] = 0;
      }
    });
    if (rowIndex) sheet.getRange(rowIndex, 1, 1, PLAYER_COLS.length).setValues([row]);
    else sheet.appendRow(row);
  } finally {
    lock.releaseLock();
  }
  return { ok: true, error: '' };
}

function cleanName_(name) {
  name = String(name || '').trim().replace(/[^A-Za-z0-9 _\-\u00C0-\u024F\u0400-\u04FF]/g, '').replace(/ +/g, ' ').trim();
  return name.substring(0, 16);
}

function join_(player, data) {
  var name = cleanName_(data.name);
  if (name.length < 3) return { ok: false, error: 'bad_name' };
  var lock = LockService.getScriptLock();
  lock.waitLock(10000);
  try {
    var sheet = sheet_('Players', PLAYER_COLS);
    var values = sheet.getLastRow() > 1 ? sheet.getRange(2, 1, sheet.getLastRow() - 1, 2).getValues() : [];
    var lower = name.toLowerCase();
    for (var i = 0; i < values.length; i++) {
      if (values[i][0] !== player && String(values[i][1]).toLowerCase() === lower) return { ok: false, error: 'taken' };
    }
    var rowIndex = findPlayer_(sheet, player);
    if (!rowIndex) {
      var row = PLAYER_COLS.map(function () { return ''; });
      row[0] = player;
      BOARDS.forEach(function (b) { row[PLAYER_COLS.indexOf(b)] = 0; });
      sheet.appendRow(row);
      rowIndex = sheet.getLastRow();
    }
    sheet.getRange(rowIndex, 2, 1, 3).setValues([[/^[+\-@]/.test(name) ? "'" + name : name, new Date(), cleanText_(data.platform, 40)]]);
  } finally {
    lock.releaseLock();
  }
  return { ok: true, error: '', name: name };
}

// The top places of one tab (joined players only), and where this player is.
function top_(p) {
  var board = BOARDS.indexOf(p.board) >= 0 ? p.board : 'mined';
  var size = Math.max(1, Math.min(100, Number(p.size) || 50));
  var player = cleanId_(p.player);
  var sheet = sheet_('Players', PLAYER_COLS);
  var col = PLAYER_COLS.indexOf(board);
  var values = sheet.getLastRow() > 1 ? sheet.getRange(2, 1, sheet.getLastRow() - 1, PLAYER_COLS.length).getValues() : [];
  var joined = values.filter(function (r) { return String(r[1]) !== ''; });
  joined.sort(function (a, b) { return (Number(b[col]) || 0) - (Number(a[col]) || 0); });
  var rows = [], myRank = 0;
  for (var i = 0; i < joined.length; i++) {
    var r = joined[i];
    if (r[0] === player) myRank = i + 1;
    if (i < size) rows.push({ rank: i + 1, name: String(r[1]), value: Number(r[col]) || 0, text: String(r[col + 1] || ''), me: r[0] === player });
  }
  if (!myRank) {
    // Not joined (or not sent yet): where their score would be.
    var mine = num_(p.value, LIMITS[board]);
    myRank = 1 + joined.filter(function (r) { return (Number(r[col]) || 0) > mine; }).length;
  }
  return { ok: true, error: '', board: board, rows: rows, myRank: myRank, players: joined.length };
}

// ---- Dashboard -------------------------------------------------------------------------------------------

function makeDashboard_() {
  var book = SpreadsheetApp.getActive();
  var sheet = book.getSheetByName('Dashboard') || book.insertSheet('Dashboard', 0);
  sheet.clear();
  sheet.getCharts().forEach(function (c) { sheet.removeChart(c); });
  var cells = [
    ['AI Takeover statistics', ''],
    ['Players (browsers)', '=COUNTA(Players!A2:A)'],
    ['Joined the leaderboard', '=COUNTIF(Players!B2:B,"?*")'],
    ['Visits', '=COUNTIF(Events!F2:F,"session_start")'],
    ['Hours played (all players)', '=SUM(IFERROR(QUERY(Snapshots!B2:H,"select max(H) where B is not null group by B label max(H) \'\'",0),0))/3600'],
    ['Average protest answer time (s)', '=IFERROR(AVERAGEIF(Events!F2:F,"protest_answered",Events!H2:H),"")'],
    ['Average data stolen per protest', '=IFERROR(AVERAGEIF(Events!F2:F,"protest_answered",Events!I2:I),"")'],
    ['Average streak lost to a wrong key', '=IFERROR(AVERAGEIF(Events!F2:F,"streak_wrong",Events!H2:H),"")'],
    ['Longest streak', '=MAX(Players!L2:L)'],
    ['Fastest typing (letters/min)', '=MAX(Players!J2:J)'],
    ['Highest multiplier', '=MAX(Players!N2:N)']
  ];
  sheet.getRange(1, 1, cells.length, 2).setValues(cells);
  sheet.getRange('A1').setFontWeight('bold').setFontSize(14);
  sheet.setColumnWidth(1, 260);

  sheet.getRange('D1').setValue('What happens (events)').setFontWeight('bold');
  sheet.getRange('D2').setFormula('=QUERY(Events!F2:F,"select F, count(F) where F is not null group by F order by count(F) desc label F \'Event\', count(F) \'Times\'",0)');
  sheet.getRange('G1').setValue('Bonuses won (captchas)').setFontWeight('bold');
  sheet.getRange('G2').setFormula('=QUERY(Events!F2:G,"select G, count(G) where F = \'bonus\' group by G order by count(G) desc label G \'Bonus\', count(G) \'Times\'",0)');
  sheet.getRange('J1').setValue('Ad moments (best times to offer a bonus)').setFontWeight('bold');
  sheet.getRange('J2').setFormula('=QUERY(Events!F2:G,"select G, count(G) where F = \'ad_moment\' group by G order by count(G) desc label G \'Moment\', count(G) \'Times\'",0)');
  sheet.getRange('M1').setValue('Upgrades bought').setFontWeight('bold');
  sheet.getRange('M2').setFormula('=QUERY(Events!F2:I,"select G, count(G), max(H), sum(I) where F = \'upgrade\' group by G order by count(G) desc label G \'Upgrade\', count(G) \'Times\', max(H) \'Top level\', sum(I) \'Data spent\'",0)');
  sheet.getRange('R1').setValue('Over time (minutes played, all players)').setFontWeight('bold');
  sheet.getRange('R2').setFormula('=QUERY(Snapshots!H2:P,"select H/60, J, K, L, N, P where H is not null order by H label H/60 \'Minutes played\', J \'Current data\', K \'Total data\', L \'Income per second\', N \'Spent\', P \'Stolen\'",0)');
  sheet.getRange('Y1').setValue('Protests over time').setFontWeight('bold');
  sheet.getRange('Y2').setFormula('=QUERY(Events!E2:I,"select E/60, H, I where F = \'protest_answered\' order by E label E/60 \'Minutes into the visit\', H \'Seconds to answer\', I \'Data stolen\'",0)');

  var charts = [
    { title: 'Total data over time', range: 'R2:R500', series: 'T2:T500', row: 14, col: 1 },
    { title: 'Current data over time', range: 'R2:R500', series: 'S2:S500', row: 14, col: 7 },
    { title: 'Income per second over time', range: 'R2:R500', series: 'U2:U500', row: 34, col: 1 },
    { title: 'Spending over time', range: 'R2:R500', series: 'V2:V500', row: 34, col: 7 },
    { title: 'Seconds to answer a protest', range: 'Y2:Y500', series: 'Z2:Z500', row: 54, col: 1 },
    { title: 'Data stolen per protest', range: 'Y2:Y500', series: 'AA2:AA500', row: 54, col: 7 }
  ];
  charts.forEach(function (c) {
    var chart = sheet.newChart()
      .setChartType(Charts.ChartType.SCATTER)
      .addRange(sheet.getRange(c.range))
      .addRange(sheet.getRange(c.series))
      .setNumHeaders(1)
      .setPosition(c.row, c.col, 0, 0)
      .setOption('title', c.title)
      .setOption('legend', { position: 'none' })
      .setOption('pointSize', 3)
      .build();
    sheet.insertChart(chart);
  });
}
