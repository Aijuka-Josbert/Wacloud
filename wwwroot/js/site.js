// Confirm destructive actions and show clear loading feedback on POST forms.
document.addEventListener("DOMContentLoaded", function () {
    document.querySelectorAll("form").forEach(function (form) {
        form.addEventListener("submit", function (event) {
            if (form.method && form.method.toLowerCase() === "get") {
                return;
            }

            const confirmMessage = form.getAttribute("data-confirm");
            if (confirmMessage && !window.confirm(confirmMessage)) {
                event.preventDefault();
                return;
            }

            if (event.defaultPrevented) {
                return;
            }

            // Respect jQuery Unobtrusive Validation when present.
            if (window.jQuery && window.jQuery(form).data("validator") && !window.jQuery(form).valid()) {
                return;
            }

            const submitBtn = form.querySelector('button[type="submit"]');
            if (!submitBtn || submitBtn.disabled) {
                return;
            }

            const loadingText = submitBtn.getAttribute("data-loading-text") || "Processing...";
            submitBtn.disabled = true;
            submitBtn.innerHTML =
                '<span class="spinner-border spinner-border-sm me-2" role="status" aria-hidden="true"></span>' +
                loadingText;
        });
    });
});
