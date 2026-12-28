# OmniPort demo reference files

This folder contains a small cross-format demo dataset for OmniPort.

## Purpose

The files are prepared as two compatible schemas:

- `customer-source-*` - source-side field names
- `customer-target-*` - target-side field names

They describe the same records, but the column/property names differ so you can
demo template inference, field mapping, and format conversion.

## Suggested mapping

| Source field | Target field | Type |
| --- | --- | --- |
| `CustomerId` | `ClientCode` | Integer |
| `FullName` | `DisplayName` | String |
| `Email` | `EmailAddress` | String |
| `IsActive` | `Enabled` | Boolean |
| `SignupDate` | `RegisteredAt` | DateTime |
| `BalanceUsd` | `CreditLimit` | Decimal |
| `CountryCode` | `RegionCode` | String |

## Included formats

- `.csv`
- `.json`
- `.xml`
- `.xlsx`

## XML note

XML files use the `<record>` node structure expected by the current OmniPort XML
parser.
## Nested JSON example

Use [orders-source.json](orders-source.json) as the input and [orders-target.json](orders-target.json) as the output sample. The mapping editor can suggest `order_id` → `orderId`, `customer.full_name` → `customer.fullName`, and the unchanged email and items paths. The result keeps the original order identifier and both items. The output sample contains placeholders for the structure.
