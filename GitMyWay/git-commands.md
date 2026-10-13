Here’s a list of common Git commands with frequently used switches:

## **Setup & Configuration**
```bash
git config --global user.name "Your Name"     # Set global username
git config --global user.email "email@example.com"  # Set global email
git config --list                               # Show all config settings
```

## **Starting a Repository**
```bash
git init                                      # Initialize new repo
git clone <repo-url>                         # Clone existing repo
git clone --depth 1 <repo-url>               # Shallow clone (latest commit only)
git clone --branch <branch-name> <repo-url>  # Clone specific branch
```

## **Basic Workflow**
```bash
git status                                    # Show working directory status
git status -s                                 # Short format status
git add <file>                                # Stage file
git add .                                     # Stage all changes
git add -A                                    # Stage all (including deletions)
git add -p <file>                             # Stage interactively (hunks)
git commit -m "message"                       # Commit with message
git commit -a -m "message"                    # Auto-stage & commit tracked files
git commit --amend -m "new message"           # Amend last commit
```

## **Viewing History**
```bash
git log                                       # Show commit history
git log --oneline                             # One line per commit
git log --graph                               # Show branch graph
git log --since="2 days ago"                  # Limit by time
git log --grep="pattern"                      # Search commits
git log -n 5                                  # Last 5 commits
git log -p                                    # Show diffs in log
git diff                                      # Show unstaged changes
git diff --staged                             # Show staged changes
git diff <commit1> <commit2>                  # Diff between commits
git show <commit-hash>                        # Show commit details
git show --name-only                          # Show changed files only
```

## **Branching**
```bash
git branch                                    # List branches
git branch -r                                 # List remote branches
git branch -a                                 # List all (local+remote)
git branch <branch-name>                      # Create branch
git branch -d <branch-name>                   # Delete branch (safe)
git branch -D <branch-name>                   # Force delete branch
git branch -m <old-name> <new-name>           # Rename branch
git checkout <branch-name>                    # Switch branch
git checkout -b <branch-name>                 # Create & switch
git switch <branch-name>                      # Newer switch command
git switch -c <branch-name>                   # Create & switch (newer)
git merge <branch-name>                       # Merge branch into current
git merge --no-ff <branch-name>               # Merge without fast-forward
```

## **Remote Repositories**
```bash
git remote -v                                 # Show remotes with URLs
git remote add origin <url>                   # Add remote named 'origin'
git remote remove <name>                      # Remove remote
git fetch                                     # Download from remote
git fetch --prune                             # Remove stale remote branches
git pull                                      # Fetch + merge
git pull --rebase                             # Fetch + rebase
git push origin <branch-name>                 # Push branch to remote
git push -u origin <branch-name>              # Set upstream and push
git push --force origin <branch-name>         # Force push (dangerous)
git push origin --delete <branch-name>        # Delete remote branch
```

## **Undoing Changes**
```bash
git restore <file>                            # Discard unstaged changes
git restore --staged <file>                   # Unstage file
git reset <commit-hash>                       # Undo commits (keep changes)
git reset --hard <commit-hash>                # Undo commits (discard changes)
git reset HEAD~1                              # Undo last commit (keep changes)
git revert <commit-hash>                      # Create inverse commit
```

## **Stashing**
```bash
git stash                                     # Save uncommitted work
git stash save "message"                      # Stash with description
git stash list                                # List stashes
git stash apply                               # Apply latest stash (keep it)
git stash pop                                 # Apply and remove latest stash
git stash drop                                # Remove latest stash
git stash clear                               # Remove all stashes
```

## **Cleanup & Maintenance**
```bash
git clean -n                                  # Preview files to remove
git clean -fd                                 # Remove untracked files & dirs
git gc                                        # Garbage collect & optimize
git prune                                     # Remove unreachable objects
git reflog                                    # Show history of HEAD moves
```

## **Debugging & Advanced**
```bash
git bisect start                              # Begin binary search for bug
git bisect bad                                # Mark current as bad
git bisect good <commit-hash>                 # Mark commit as good
git blame <file>                              # Show who changed each line
git blame -L 10,20 <file>                     # Specific line range
git grep "text"                               # Search codebase
git grep -n "text"                            # Show line numbers
git tag <tag-name>                            # Create lightweight tag
git tag -a <tag-name> -m "message"            # Create annotated tag
git tag -d <tag-name>                         # Delete tag
git push origin --tags                        # Push all tags
```

## **Aliases (Useful shortcuts)**
```bash
git config --global alias.co checkout
git config --global alias.br branch
git config --global alias.ci commit
git config --global alias.st status
git config --global alias.unstage 'reset HEAD --'
git config --global alias.last 'log -1 HEAD'
```

> **Note:** Use `git help <command>` or `git <command> --help` for detailed info on any command.

vahid