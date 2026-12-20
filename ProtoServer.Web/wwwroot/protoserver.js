// What the .NET side (Program.cs) needs from the page.
export function origin() { return window.location.origin; }

export function setTitle(title) { document.title = title; }

// localStorage can be unavailable (private mode, blocked storage): preferences then last for the session only.
export const storage = {
    get(key) { try { return window.localStorage.getItem(key); } catch { return null; } },
    set(key, value) { try { window.localStorage.setItem(key, value); } catch { } },
    remove(key) { try { window.localStorage.removeItem(key); } catch { } },
};
