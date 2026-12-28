/**
 * Removes auth keys earlier versions kept in localStorage. Nothing about the session is stored there now; sign-in
 * state lives in memory (AuthProvider). Storage can be blocked, which leaves nothing to clear.
 */
export const clearAuthSession = () => {
  try {
    // The cached display profile.
    localStorage.removeItem("vaultbudget-user");
    // Earlier JWT-in-localStorage work.
    localStorage.removeItem("vaultbudget-auth");
    localStorage.removeItem("vaultbudget-token");
    // The old client-side Google bypass flag.
    localStorage.removeItem("vaultbudget-google-stub");
  } catch {
    // Nothing to clear.
  }
};
