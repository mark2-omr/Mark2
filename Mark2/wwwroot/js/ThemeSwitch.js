const darkModeKey = 'mark2-dark-mode';

// The mode that the user has selected, or null to follow the system.
function getSelectedDarkMode() {
    try {
        const value = localStorage.getItem(darkModeKey);
        return value === null ? null : value === 'true';
    } catch {
        // The storage can be blocked by the browser.
        return null;
    }
}

function selectDarkMode(value) {
    try {
        localStorage.setItem(darkModeKey, value);
    } catch {
        // The mode is still used until the page is closed.
    }
}

function getSystemDarkMode() {
    return matchMedia('(prefers-color-scheme: dark)').matches;
}

// The startup screen is shown before the app starts, so its mode is set here.
document.documentElement.classList.toggle('boot-dark', getSelectedDarkMode() ?? getSystemDarkMode());

// Switch the theme without CSS transitions so that every element changes its colors at once.
function suppressThemeTransitions() {
    document.documentElement.classList.add('theme-switching');
}

function restoreThemeTransitions() {
    // Apply the new theme colors before enabling transitions again.
    getComputedStyle(document.body).backgroundColor;
    document.documentElement.classList.remove('theme-switching');
}
