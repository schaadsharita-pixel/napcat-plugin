const path = require('path');
const fs = require('fs');
const CurrentPath = path.dirname(__filename);

// === 🛠 控制台乱码修复 ===
// 根因: NapCatWinBootMain.exe 用 C 运行时 printf 读取 pipe 输出
//       C 运行时按系统 ANSI 编码(936 GBK)解读 pipe 中的字节
// 修复: 用 iconv-lite 把字符串编码为 GBK 字节再写 pipe
(function fixConsoleOutput() {
  const STRIP_ANSI = /\x1B\[[0-9;]*[a-zA-Z]/g;

  // 加载 iconv-lite 做 GBK 编码（napcat 依赖中包含）
  var iconv = null;
  try { iconv = require('iconv-lite'); } catch (e) {}

  // GBK 编码函数
  function encodeGBK(str) {
    if (iconv) {
      try { return iconv.encode(str, 'gbk'); } catch (e) {}
    }
    // 降级: 直接写 UTF-8 (可能乱码)
    return Buffer.from(str, 'utf8');
  }

  // 保存原始 write 方法
  var origStdoutWrite = process.stdout.write.bind(process.stdout);
  var origStderrWrite = process.stderr.write.bind(process.stderr);

  // 重写 stdout.write: ANSI剥离 → GBK编码 → 写pipe
  process.stdout.write = function(chunk, encoding, cb) {
    var str = typeof chunk === 'string' ? chunk : 
              Buffer.isBuffer(chunk) ? chunk.toString('utf8') : String(chunk);
    str = str.replace(STRIP_ANSI, '');
    var gbkBuf = encodeGBK(str);
    if (iconv) {
      return origStdoutWrite(gbkBuf, cb);
    }
    return origStdoutWrite(str, 'utf8', cb);
  };

  process.stderr.write = function(chunk, encoding, cb) {
    var str = typeof chunk === 'string' ? chunk :
              Buffer.isBuffer(chunk) ? chunk.toString('utf8') : String(chunk);
    str = str.replace(STRIP_ANSI, '');
    var gbkBuf = encodeGBK(str);
    if (iconv) {
      return origStderrWrite(gbkBuf, cb);
    }
    return origStderrWrite(str, 'utf8', cb);
  };
})();

// === 🛠 日志文件修复：新 .log 文件自动加入 UTF-8 BOM ===
const BOM = Buffer.from([0xEF, 0xBB, 0xBF]);
function needsBom(p) { return typeof p === 'string' && p.endsWith('.log') && !fs.existsSync(p); }

// 修复1: winston 使用的 createWriteStream
const origCreateWriteStream = fs.createWriteStream;
fs.createWriteStream = function(p, opts) {
  const stream = origCreateWriteStream.call(fs, p, opts);
  if (needsBom(p)) {
    stream.once('open', function() { stream.write(BOM); });
  }
  return stream;
};

// 修复2: 插件直接使用的 writeFileSync
const origWriteFileSync = fs.writeFileSync;
fs.writeFileSync = function(p, data, opts) {
  if (needsBom(p) && typeof data === 'string') {
    data = BOM.toString() + data;
  }
  return origWriteFileSync.call(fs, p, data, opts);
};

// 修复3: 插件使用的 appendFileSync
const origAppendFileSync = fs.appendFileSync;
fs.appendFileSync = function(p, data, opts) {
  if (needsBom(p)) {
    origAppendFileSync.call(fs, p, BOM, opts);
  }
  return origAppendFileSync.call(fs, p, data, opts);
};

(async () => {
  await import('file://' + path.join(CurrentPath, './napcat/napcat.mjs'));
})();
