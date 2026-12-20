# Managing Net Controllers (SuperAdmin)

How to add and update net controllers in bulk with the CSV import, and how the QRZ **Lookup** button fills in contact details.

---

## CSV import

**Net Controllers → Import** takes a CSV file and adds or updates controllers. The file is treated as the **master list**.

### File format

A header row is required. Download a template from the Import page.

```
Callsign,Name,Email,Phone,MemberNumber
W1ABC,Jane Smith,jane@example.com,555-1234,12345
```

| Column | Required | Notes |
|---|---|---|
| Callsign | Yes | Uppercased automatically |
| Name | Yes | |
| Email | No | Used for account invitations |
| Phone | No | |
| MemberNumber | No | OMISS member number. Strongly recommended: it is how a callsign change is recognised |

### How a row is matched

A row matches an existing controller when **either** its callsign **or** its member number matches. Member numbers are the stable key because callsigns change.

| Situation | Result |
|---|---|
| No match on callsign or member number | **Added** as a new, active controller |
| Matches by callsign or member number | **Updated** (see below) |
| Matches, and nothing would change | Counted as *unchanged*; nothing is written |

### What an update changes

| Field | Behaviour |
|---|---|
| Callsign | Replaced with the file's callsign (this is how a new call is picked up) |
| Name | Replaced with the file's name |
| Email, Phone | Replaced **only when the file's cell is not blank**. A blank cell keeps what's stored |
| Member number | Filled in if the stored one is blank; never changed otherwise |

Assignments, availability and account links follow the controller, so renaming a callsign does not break anything.

### Rows that are rejected

Rejected rows are listed with the reason and are not imported. The rest of the file still imports.

- Callsign or name missing, or email not a valid address.
- The callsign belongs to one controller and the member number to another. Fix one of them by hand first.
- The callsign matches but the stored member number is different. This usually means the callsign was reissued to someone else; check it by hand.
- The same callsign, member number, or controller appears more than once in the file. The first row wins.

### Preview and confirm

Uploading never changes anything by itself. The preview page shows, in order:

1. Rows with errors.
2. Existing controllers to update, with each change as *old → new*.
3. New controllers to add.
4. A count of rows that already match.

Click the button to apply. The rows are checked again against the database at that moment, so a change made by someone else after the preview can't be overwritten blindly. The result message reports how many were added and updated.

Re-uploading the same file is safe: every row comes back as unchanged.

---

## QRZ Lookup

On **Add/Edit Net Controller**, the **Lookup** button next to Callsign fetches the operator's name (and email, with a paid QRZ XML subscription) from QRZ.com.

- Empty Name/Email fields are filled in directly; if a field already has a different value you are asked before it is replaced.
- Pressing Enter in the Callsign field runs the lookup.
- The button only appears when QRZ credentials are configured. See [configuration.md](configuration.md) (`Qrz:Username` / `Qrz:Password`). If the button is missing in production, the credentials aren't reaching the app; see the systemd note in that file.
