// Whether this build checks for updates. Smoke (private) is installed and updated by hand by its owner and has
// no releases to update from, so it keeps an off.js file beside this one and the feature stays off: the Settings
// section renders nothing and nothing asks the backend. SmokePublic has no such file, so its users get the
// check, the install button and the release notes. The switch is a file because the two repos share this code.
export const updatesEnabled = Object.keys(import.meta.glob('./off.js')).length === 0