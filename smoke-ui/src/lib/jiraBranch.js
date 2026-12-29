// The branch name for a Jira ticket: its key and the summary as a short slug, "ABC-12-fix-the-login".
export function jiraBranchName(t) {
  const slug = (t.summary ?? '').toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-+|-+$/g, '').slice(0, 50).replace(/-+$/, '')
  return slug ? `${t.key}-${slug}` : t.key
}
