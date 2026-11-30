// The app's window needs nothing from the PC that a web page can ask for: no camera,
// microphone, location, notifications, USB or anything else, and it never downloads files
// itself (updates come through the main process). So every request gets a no, without asking.

type LockableSession = Pick<Electron.Session, 'setPermissionRequestHandler' | 'setPermissionCheckHandler' | 'setDevicePermissionHandler' | 'on'>

export function lockDownSession(ses: LockableSession): void {
  ses.setPermissionRequestHandler((_contents, _permission, callback) => callback(false))
  ses.setPermissionCheckHandler(() => false)
  ses.setDevicePermissionHandler(() => false)
  ses.on('will-download', (e) => e.preventDefault())
}
