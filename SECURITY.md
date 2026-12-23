# Security policy

NexusBrowser drives the user's real Chrome with their own sessions, so safety issues matter more than usual: a way
for an agent to act in a tab it did not open (or adopt with the user's consent), to reach the local bridge without
its token, to read a password, card number or security code that should be masked (text, screenshots, PDF, network
log, console), or to keep acting during the emergency stop.

An outward gesture (a click, a box or a switch set, Enter, Space, an Alt+letter or other shortcut, a typed line break,
a drag, an accepted `confirm` or `prompt` dialog or a WebMCP tool call that says send, pay, order, publish, call,
transfer...) that runs without `confirm=true` and the one-time accord token bound to that exact action is a
vulnerability too, and so is a permanent deletion that runs through one of them without `confirm=true`. Known and
accepted on purpose: `browser_eval` and `browser_cdp_send` (`Runtime.evaluate`, `Input.dispatch*`) have full page
access and do not go through these checks; `browser_upload` and `browser_select_option` do not either, even on a site
that publishes or saves as soon as a file or an option is chosen; bare coordinates of `browser_drag_and_drop` are not
read; the page may change between the trigger read and the gesture. The other accepted limits (an icon without a name, a
question that cannot be read) are in the Security and Limits sections of the [README](README.md).

Please report such issues privately through
[GitHub private vulnerability reporting](https://github.com/pironjulien/NexusBrowser/security/advisories/new),
not in a public issue. Include the tool call, the page involved (without personal data) and what happened. You will
get an answer within a few days.

Only the latest release is supported.
