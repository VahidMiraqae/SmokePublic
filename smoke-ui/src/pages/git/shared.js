import { askConfirm } from '../../lib/confirm.js'

export function baseName(path) {
  return path.split('/').pop() || path
}

// Remotes to offer for fetch/pull/push: origin when the repo reports none.
export function remoteNames(repo) {
  const names = (repo.remotes || []).map((r) => r.name)
  return names.length ? names : ['origin']
}

export function remoteSuffix(repo, remote) {
  return remoteNames(repo).length > 1 ? ` (${remote})` : ''
}

export function openCompare(repo, base, target) {
  window.open(`/diff?repo=${encodeURIComponent(repo.id)}&mode=compare&base=${encodeURIComponent(base)}&commit=${encodeURIComponent(target)}`, '_blank', 'noopener')
}

export function collectBranchNames(node) {
  const names = []
  for (const child of node.children || []) {
    if (child.kind === 'branch' && child.branch) names.push(child.branch.name)
    else if (child.children?.length) names.push(...collectBranchNames(child))
  }
  return names
}

export function formatCommitDate(value, mode) {
  const d = new Date(value)
  if (Number.isNaN(d.getTime())) return '--'
  if (mode !== 'relative') return d.toLocaleString()
  const secs = Math.round((Date.now() - d.getTime()) / 1000)
  if (secs < 45) return 'just now'
  const mins = Math.round(secs / 60)
  if (mins < 60) return `${mins}m ago`
  const hours = Math.round(mins / 60)
  if (hours < 24) return `${hours}h ago`
  const days = Math.round(hours / 24)
  if (days < 30) return `${days}d ago`
  const months = Math.round(days / 30)
  if (months < 12) return `${months}mo ago`
  return `${Math.round(months / 12)}y ago`
}

export function copyText(text) {
  navigator.clipboard?.writeText(text).catch(() => {})
}

// `label` names the button: the operation itself, such as "Hard Reset".
export function confirmThen(message, label, action) {
  askConfirm(message, { action: label }).then((yes) => { if (yes) action() })
}
