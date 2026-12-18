// Fills Name and Email on the net controller form from a QRZ callsign lookup.
// Empty fields are filled directly; a field that already holds a different value
// is replaced only after the user confirms.
$(function () {
    var $button = $('#callsign-lookup');
    if (!$button.length) return;

    var $status = $('#callsign-lookup-status');
    var $callsign = $('#Callsign');

    function setStatus(text, cssClass) {
        $status.removeClass('text-success text-danger text-muted').addClass(cssClass).text(text);
    }

    function fill($field, label, value) {
        if (!value) return false;
        var current = $.trim($field.val());
        if (current === value) return false;
        if (current && !window.confirm('Replace ' + label + ' "' + current + '" with "' + value + '"?')) return false;
        $field.val(value).trigger('change');
        return true;
    }

    $button.on('click', function () {
        var callsign = $.trim($callsign.val()).toUpperCase();
        if (!callsign) {
            setStatus('Enter a callsign first.', 'text-danger');
            return;
        }

        $button.prop('disabled', true);
        setStatus('Looking up ' + callsign + '...', 'text-muted');

        $.getJSON($button.data('url'), { callsign: callsign })
            .done(function (r) {
                if (!r.found) {
                    setStatus(r.message || 'No result.', 'text-danger');
                    return;
                }
                fill($('#Name'), 'name', r.name);
                fill($('#Email'), 'email', r.email);
                setStatus(r.email
                    ? 'Found ' + r.callsign + '.'
                    : 'Found ' + r.callsign + '. No email is published on QRZ; enter it by hand.',
                    'text-success');
            })
            .fail(function () {
                setStatus('Lookup failed. Try again later.', 'text-danger');
            })
            .always(function () {
                $button.prop('disabled', false);
            });
    });

    // Enter in the callsign field runs the lookup instead of submitting the form.
    $callsign.on('keydown', function (e) {
        if (e.key === 'Enter') {
            e.preventDefault();
            $button.trigger('click');
        }
    });
});
