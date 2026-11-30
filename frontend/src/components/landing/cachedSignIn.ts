import { AUTH_USER_STORAGE_KEY } from "../BrandName";

/**
 * Whether this browser holds a signed-in profile, for choosing public-page buttons only. The API decides access;
 * a stale cache just leads to the sign-in check on the app side. Storage can be blocked, which reads as signed out.
 */
export const hasCachedSignIn = (): boolean => {
  try {
    return localStorage.getItem(AUTH_USER_STORAGE_KEY) !== null;
  } catch {
    return false;
  }
};
