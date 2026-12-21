// What every item can do, decided in one place. A page hands its item to <ItemMenu/> and gets the same menu whatever
// the page is; this file is the only place that says which kinds of item can be shared, and which can travel between
// workspaces. Teaching the menu a new kind is a line here and a line in Smoke/Data/ItemTransfer.cs.

// The ShareIt module that holds each kind, so a share knows where its item came from.
const SHARE_MODULE = { note: 'notes', shortcut: 'shortcuts' }

// The item kinds that can be copied or moved into another workspace (Smoke/Data/ItemTransfer.cs). The names are the
// kind ids the backend knows; a kind whose list the page holds is taken out by that page's own delete afterwards.
const TRAVEL_KINDS = {
  note: 'note', shortcut: 'shortcut', snippet: 'snippet', todo: 'todo', bankCard: 'bankCard', httpRequest: 'httpRequest',
  timer: 'timer', stopwatch: 'stopwatch', clockZone: 'clockZone', turnPerson: 'turnPerson', turnRotation: 'turnRotation',
  prayerCard: 'prayerCard', multitask: 'multitask',
}

export const shareModuleFor = (kind) => SHARE_MODULE[kind] ?? null
export const travelKindFor = (kind) => TRAVEL_KINDS[kind] ?? null

// What the two modes mean, in the words the dialogs show.
export const SHARE_MODES = [
  { id: 'readonly', label: 'Read-only', hint: 'They can see it, not change or delete it.' },
  { id: 'editable', label: 'Editable', hint: 'It becomes theirs to change.' },
]