// One command to see the app on the Android emulator:
//
//   npm run app
//
// 1. Opens the emulator (Pixel_7_API_35, in an iPhone 17 Pro Max style frame you drag to move it)
//    — or reuses it if it is already open.
// 2. Starts the backend (dotnet run, http://localhost:3000) unless it is already running.
// 3. Starts the frontend (Vite, http://localhost:5173) unless it is already running.
// 4. Connects the emulator to both ports and opens the app in its Chrome.
//
// Ctrl+C stops the backend and frontend this command started. The emulator stays open, so the next `npm run app`
// is quick. Set AVD=<name> to use a different emulator.
import { execFileSync, spawn } from 'node:child_process'
import { existsSync, readFileSync, writeFileSync } from 'node:fs'
import { createConnection } from 'node:net'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'

const FRONTEND = join(dirname(fileURLToPath(import.meta.url)), '..')
const BACKEND = join(FRONTEND, '..', 'backend')
const AVD = process.env.AVD || 'Pixel_7_API_35'
const SDK = [process.env.ANDROID_HOME, process.env.ANDROID_SDK_ROOT, join(process.env.LOCALAPPDATA || '', 'Android', 'Sdk'), 'D:\\Android\\Sdk']
  .find((dir) => dir && existsSync(join(dir, 'platform-tools')))
if (!SDK) { console.error('Android SDK not found. Set ANDROID_HOME.'); process.exit(1) }
const ADB = join(SDK, 'platform-tools', process.platform === 'win32' ? 'adb.exe' : 'adb')
const EMULATOR = join(SDK, 'emulator', process.platform === 'win32' ? 'emulator.exe' : 'emulator')
const APP_URL = 'http://localhost:5173'

const sleep = (ms) => new Promise((done) => setTimeout(done, ms))
const adb = (...args) => { try { return execFileSync(ADB, args, { encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'] }).trim() } catch { return '' } }
const portOpen = (port) => new Promise((done) => {
  const socket = createConnection({ host: '127.0.0.1', port }, () => { socket.end(); done(true) })
  socket.on('error', () => done(false))
})
// Any emulator adb knows about, even one still starting up ("offline"): opening a second copy of the same one fails.
const runningEmulator = () => adb('devices').split('\n').map((line) => line.trim().split(/\s+/))
  .find(([serial, state]) => serial?.startsWith('emulator-') && (state === 'device' || state === 'offline'))?.[0]

const children = []
function start(name, command, args, cwd) {
  console.log(`> Starting ${name}...`)
  const child = spawn(command, args, { cwd, stdio: 'inherit', shell: process.platform === 'win32' })
  children.push(child)
  return child
}
function stopAll() {
  for (const child of children) {
    if (child.exitCode !== null) continue
    if (process.platform === 'win32') { try { execFileSync('taskkill', ['/pid', String(child.pid), '/T', '/F'], { stdio: 'ignore' }) } catch {} }
    else child.kill()
  }
}
process.on('SIGINT', () => { stopAll(); console.log('\nBackend and frontend stopped. The emulator stays open.'); process.exit(0) })

// The emulator resets its window to a size taller than a laptop screen when it closes, which pushes the frame (the part
// you drag to move it) out of reach. Before opening it, put the window at the top-left, scaled so the whole phone fits.
// Set EMULATOR_SCALE to make it bigger or smaller. The default 0.4226 shows the Realme C25s frame (828x1770) at the real
// phone's size, 16.45 cm tall: about 935 pixels on this 34x19 cm, 1920x1080 screen. Windows' 125% scaling multiplies the
// scale, so 1770 x 0.4226 x 1.25 = 935.
function keepWindowOnScreen() {
  const avdHome = process.env.ANDROID_AVD_HOME || join(process.env.USERPROFILE || process.env.HOME || '', '.android', 'avd')
  const file = join(avdHome, `${AVD}.avd`, 'emulator-user.ini')
  if (!existsSync(file)) return
  const scale = Number(process.env.EMULATOR_SCALE) || 0.4226
  const text = readFileSync(file, 'utf8')
    .replace(/^window\.x = .*$/m, 'window.x = 40')
    .replace(/^window\.y = .*$/m, 'window.y = 0')
    .replace(/^window\.scale = .*$/m, `window.scale = ${scale.toFixed(6)}`)
  writeFileSync(file, text)
}

// 1. Emulator
let serial = runningEmulator()
if (serial) console.log(`> Emulator already open (${serial}).`)
else {
  console.log(`> Opening emulator ${AVD}...`)
  keepWindowOnScreen()
  spawn(EMULATOR, ['-avd', AVD], { detached: true, stdio: 'ignore', windowsHide: true }).unref()
}

// 2 + 3. Backend and frontend (skipped when already running)
if (await portOpen(3000)) console.log('> Backend already running on http://localhost:3000')
else start('backend', 'dotnet', ['run'], BACKEND)
if (await portOpen(5173)) console.log('> Frontend already running on http://localhost:5173')
else start('frontend', 'npx', ['vite', '--host', '127.0.0.1', '--port', '5173', '--strictPort'], FRONTEND)

// Wait for the emulator to finish booting.
for (let i = 0; !serial || adb('-s', serial, 'shell', 'getprop', 'sys.boot_completed') !== '1'; i++) {
  if (i === 0 && !serial) console.log('> Waiting for the emulator to boot...')
  if (i > 180) { console.error('Emulator did not finish booting in 3 minutes.'); stopAll(); process.exit(1) }
  await sleep(1000)
  serial ||= runningEmulator()
}

// 4. Connect the ports and open the app.
for (const port of [5173, 3000]) adb('-s', serial, 'reverse', `tcp:${port}`, `tcp:${port}`)
for (let i = 0; !(await portOpen(5173)) && i < 60; i++) await sleep(1000)
// The application_id extra makes Chrome reuse the same tab on every run instead of piling up new ones. Right after a
// fresh boot the home screen can still take over, so try again until Chrome is in front.
for (let i = 0; i < 5; i++) {
  adb('-s', serial, 'shell', 'am', 'start', '-a', 'android.intent.action.VIEW', '-d', APP_URL,
    '-e', 'com.android.browser.application_id', 'smartcommute', 'com.android.chrome')
  await sleep(4000)
  if (adb('-s', serial, 'shell', 'dumpsys', 'window').match(/mCurrentFocus=.*com\.android\.chrome/)) break
}
console.log(`\n> App opened in the emulator's Chrome: ${APP_URL}`)
console.log('> Press Ctrl+C to stop the backend and frontend (the emulator stays open).\n')
