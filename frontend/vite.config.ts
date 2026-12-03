import { execSync } from 'node:child_process'
import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'

/**
 * The commit this web build came from, for the public /version page. Read from git, which Vercel's shallow
 * clone still has for the commit it builds; VERCEL_GIT_COMMIT_SHA covers the SHA if git is missing. Empty
 * values mean "dev".
 */
function git(format: string): string {
  try {
    return execSync(`git log -1 --format=${format}`, { stdio: ['ignore', 'pipe', 'ignore'] }).toString().trim()
  } catch {
    return ''
  }
}

const commit = git('%H') || process.env.VERCEL_GIT_COMMIT_SHA || ''
const committedAt = git('%cI')

// https://vite.dev/config/
export default defineConfig({
  plugins: [react()],
  define: {
    __BUILD_COMMIT__: JSON.stringify(commit),
    __BUILD_COMMITTED_AT__: JSON.stringify(committedAt),
  },
})
