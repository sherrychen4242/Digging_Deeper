mergeInto(LibraryManager.library, {
  IsMobileWebGlBrowser: function() {
    var userAgent = navigator.userAgent || navigator.vendor || window.opera || '';
    var isMobileUserAgent = /Android|webOS|iPhone|iPad|iPod|BlackBerry|IEMobile|Opera Mini/i.test(userAgent);
    var isTabletUsingDesktopUserAgent = /Macintosh/i.test(userAgent) && navigator.maxTouchPoints > 1;
    return isMobileUserAgent || isTabletUsingDesktopUserAgent ? 1 : 0;
  }
});