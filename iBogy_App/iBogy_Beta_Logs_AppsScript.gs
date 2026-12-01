/**
 * iBOGY Beta Diagnostics Log Receiver (Google Apps Script Web App)
 * Author: by BOGY (iBOGY FOR MOBILE SERVICES)
 *
 * Works directly in a standalone https://script.google.com project (NO Sheet ID needed!).
 * Automatically creates inside your Google Drive:
 *   1) Folder: "iBogy_Beta_Logs"
 *   2) Full sanitized .log file for every report: iBogy_YYYYMMDD_HHmmss_<OS>_b<Build>_<Device>.log
 *   3) Auto-managed Google Sheet "iBogy_Beta_Summary" inside the same folder with a summary row + direct link to each log!
 *
 * HOW TO DEPLOY (5 simple steps):
 *   1. Delete everything inside Code.gs and paste THIS entire file.
 *   2. Click Save (Ctrl+S), and rename project at top to "iBogy Beta Logs".
 *   3. Click blue "Deploy" button (top-right) -> "New deployment".
 *   4. Click the gear icon next to "Select type" -> choose "Web app":
 *      - Description: iBogy Beta Logs
 *      - Execute as: Me
 *      - Who has access: Anyone
 *   5. Click "Deploy" -> "Authorize access" (if Google says unverified app: Advanced -> Go to iBogy Beta Logs -> Allow)
 *      -> Copy the Web App URL (ends with /exec) and send ONLY that link!
 */

const FOLDER_NAME      = 'iBogy_Beta_Logs';
const SHEET_NAME       = 'iBogy_Beta_Summary';
const EXPECTED_TOKEN   = 'iBogy-Beta-2026';
const MAX_LOG_BYTES    = 260000;
const MAX_LOGS_PER_DAY = 100; // Daily anti-spam cap to protect your Google Drive storage

function doPost(e) {
  try {
    if (!e || !e.postData || !e.postData.contents) {
      return jsonResponse({ ok: false, error: 'Empty body' });
    }
    if (e.postData.contents.length > MAX_LOG_BYTES) {
      return jsonResponse({ ok: false, error: 'Payload too large' });
    }

    const data = JSON.parse(e.postData.contents);
    if (EXPECTED_TOKEN && data.appToken !== EXPECTED_TOKEN) {
      return jsonResponse({ ok: false, error: 'Invalid token' });
    }

    const logText = String(data.logText || '');
    if (!logText.trim()) {
      return jsonResponse({ ok: false, error: 'Empty logText' });
    }

    // Daily rate-limit guard (uses ScriptProperties + LockService so Drive cannot be spammed)
    if (!checkAndIncrementDailyQuota_()) {
      return jsonResponse({ ok: false, error: 'Daily log quota reached — try again tomorrow' });
    }

    const folder     = getOrCreateFolder_(FOLDER_NAME);
    const now        = new Date();
    const tsFile     = Utilities.formatDate(now, 'Africa/Cairo', 'yyyyMMdd_HHmmss');
    const tsReadable = Utilities.formatDate(now, 'Africa/Cairo', 'yyyy-MM-dd HH:mm:ss');
    const osClean    = sanitize_(data.osTag || 'Windows');
    const buildClean = sanitize_(data.osBuild || '0');
    const devClean   = sanitize_(data.deviceType || 'PC');
    const fileName   = 'iBogy_' + tsFile + '_' + osClean + '_b' + buildClean + '_' + devClean + '.log';

    const header = [
      '=== iBOGY BETA UPLOAD METADATA ===',
      'Received (Cairo): ' + tsReadable,
      'Version         : ' + (data.version || ''),
      'OS              : ' + (data.osTag || '') + ' (Build ' + (data.osBuild || '') + ', LTSC=' + Boolean(data.isLtsc) + ')',
      'Hardware        : ' + (data.pcModel || '') + ' (' + (data.deviceType || '') + ', RAM=' + (data.ramGb || 0) + ' GB)',
      'Summary         : ' + (data.summary || ''),
      '==================================',
      ''
    ].join('\n');

    const logFile = folder.createFile(fileName, header + logText, MimeType.PLAIN_TEXT);

    // Also log a summary row inside Google Sheet "iBogy_Beta_Summary" in the same folder
    try {
      const sheet = getOrCreateSummarySheet_(folder, SHEET_NAME);
      sheet.appendRow([
        tsReadable,
        safeCell_(data.version || ''),
        safeCell_(data.osTag || ''),
        safeCell_(data.osBuild || ''),
        Boolean(data.isLtsc) ? 'Yes' : 'No',
        safeCell_(data.deviceType || ''),
        safeCell_(data.pcModel || ''),
        Number(data.ramGb || 0),
        safeCell_(data.summary || ''),
        logFile.getUrl()
      ]);
    } catch (sheetErr) {
      // Even if Sheet append fails, the .log file is already safely saved in Drive!
    }

    return jsonResponse({ ok: true, file: fileName });
  } catch (err) {
    return jsonResponse({ ok: false, error: String(err) });
  }
}

function doGet() {
  return jsonResponse({
    ok: true,
    service: 'iBOGY Beta Log Receiver (by BOGY)',
    status: 'running'
  });
}

function getOrCreateFolder_(name) {
  const it = DriveApp.getFoldersByName(name);
  if (it.hasNext()) return it.next();
  return DriveApp.createFolder(name);
}

function getOrCreateSummarySheet_(folder, name) {
  const files = folder.getFilesByName(name);
  let ss;
  if (files.hasNext()) {
    ss = SpreadsheetApp.openById(files.next().getId());
  } else {
    ss = SpreadsheetApp.create(name);
    const ssFile = DriveApp.getFileById(ss.getId());
    ssFile.moveTo(folder);
    const sh = ss.getActiveSheet();
    sh.setName('Beta_Logs');
    sh.appendRow([
      'Time (Cairo)',
      'Version',
      'OS',
      'Build',
      'LTSC',
      'Device',
      'PC Model',
      'RAM (GB)',
      'Summary',
      'Full Log Link'
    ]);
    sh.setFrozenRows(1);
    sh.getRange(1, 1, 1, 10).setFontWeight('bold').setBackground('#FF6600').setFontColor('#FFFFFF');
  }
  return ss.getActiveSheet();
}

function checkAndIncrementDailyQuota_() {
  const lock = LockService.getScriptLock();
  try {
    lock.waitLock(5000);
    const props = PropertiesService.getScriptProperties();
    const today = Utilities.formatDate(new Date(), 'Africa/Cairo', 'yyyy-MM-dd');
    const savedDay = props.getProperty('QUOTA_DAY') || '';
    let count = Number(props.getProperty('QUOTA_COUNT') || '0');
    if (savedDay !== today) {
      count = 0;
      props.setProperty('QUOTA_DAY', today);
    }
    if (count >= MAX_LOGS_PER_DAY) {
      return false;
    }
    props.setProperty('QUOTA_COUNT', String(count + 1));
    return true;
  } catch (err) {
    // Fail-closed under lock contention / burst spam so quota cannot be bypassed
    return false;
  } finally {
    try { lock.releaseLock(); } catch (e) {}
  }
}

function safeCell_(val) {
  const s = String(val || '').replace(/[\r\n]+/g, ' ').substring(0, 200);
  // Prevent Google Sheets Formula Injection (=, +, -, @, tab)
  return /^[=+\-@\t]/.test(s) ? ("'" + s) : s;
}

function sanitize_(s) {
  return String(s).replace(/[^a-zA-Z0-9_-]/g, '').substring(0, 24) || 'NA';
}

function jsonResponse(obj) {
  return ContentService
    .createTextOutput(JSON.stringify(obj))
    .setMimeType(ContentService.MimeType.JSON);
}
