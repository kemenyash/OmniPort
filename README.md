# OmniPort

**Turn incoming files and feeds into data your next system can use.**

OmniPort is a self-hosted .NET app for converting CSV, Excel, JSON, and XML. Convert a file in seconds, build a reusable field mapping from two examples, or schedule a URL feed and give downstream systems one stable link.

![OmniPort walkthrough showing a conversion preview, field mapping, and automation check history](docs/media/omniport-demo.gif)

[**Watch the walkthrough (MP4)**](docs/media/omniport-demo.mp4) · [Try the sample data](#try-the-sample-data) · [Run locally](#run-locally)

## Choose your workflow

| Workflow | What you can do |
| --- | --- |
| **Quick conversion** | Open a file, choose JSON or CSV, and preview the result before exporting. A saved template is optional. |
| **Transform from two samples** | Supply a source file and an example of the result. Review suggested mappings, choose or skip fields, then save the rules for reuse. The output sample defines the shape without supplying output records. |
| **Automations** | Schedule an HTTP or HTTPS source, pin a version of its mapping, and inspect manual and scheduled checks. Consumers can use a stable link to the last successful output. |
| **History** | Search file and URL conversions, download results, or reuse a template for a new source. |

![English conversion workspace previewing JSON output from a customer CSV](docs/media/conversion.png)

### Map fields from real examples

The editor shows target fields, source paths, types, and example values side by side. Use it to map nested JSON objects and carry whole arrays into the result.

![English field-mapping editor mapping customer CSV columns to a JSON output sample](docs/media/field-mapping.png)

### Keep URL feeds running

Run a check immediately or set an interval. Pause a schedule, switch to a different version of the same template, and use the check history to identify missing or invalid fields.

![English automation view with check history, schedule controls, and a stable result link](docs/media/automations.png)

The stable result route is `/watch/{watchedUrlId}/latest`. If a later check fails, the link continues to serve the previous successful result.

## Try the sample data

All files below contain fictional demonstration records. See the [sample catalog](demo/reference-files/README.md) for the full format matrix.

| Try this | Source | Output example |
| --- | --- | --- |
| **Quick conversion** | [Customer CSV](demo/reference-files/customer-source.csv) | Choose JSON in the app |
| **Rename fields and convert types** | [Customer CSV](demo/reference-files/customer-source.csv) | [Customer JSON](demo/reference-files/customer-target.json) |
| **Map nested objects and copy an array** | [Order JSON](demo/reference-files/orders-source.json) | [Order output JSON](demo/reference-files/orders-target.json) |

For the customer example, open **Conversion → Transform from two samples**, choose both files, and match these fields before selecting **Preview**.

| Source field | Output field |
| --- | --- |
| `CustomerId` | `ClientCode` |
| `FullName` | `DisplayName` |
| `Email` | `EmailAddress` |
| `IsActive` | `Enabled` |
| `SignupDate` | `RegisteredAt` |
| `BalanceUsd` | `CreditLimit` |
| `CountryCode` | `RegionCode` |

## Formats

| Input | Extensions |
| --- | --- |
| CSV | `.csv` |
| Excel | `.xls`, `.xlsx` |
| JSON | `.json` |
| XML | `.xml` with `record` elements |

Quick conversion and the two-sample editor export **JSON or CSV**. Template-based execution also supports **XML** output. Excel is an input format. When exporting nested data to CSV, object paths become column names. You can select an array to export its elements as rows.

## Run locally

Install the **.NET 10 SDK**. From the repository root, build and start the app.

```bash
dotnet build OmniPort.sln
cd src/Web
dotnet run
```

Open the URL printed by the app. The workspace requires sign-in with a provisioned account. Use an administrator account to manage users. Select **English** or **Українська** in the app header.

The app applies EF Core migrations on startup and uses SQLite. Back up the database and generated results before upgrading an existing installation.

## Development

| Project | Responsibility |
| --- | --- |
| [BusinessLogic](src/BusinessLogic) | Contracts, mapping rules, and conversion models |
| [Infrastructure](src/Infrastructure) | SQLite and EF Core, parsers, and HTTP source access |
| [Presentation](src/Presentation) | View models, conversion coordination, and UI state |
| [Web](src/Web) | Blazor UI, English and Ukrainian resources, API endpoints, and the automation worker |

Run the tests from the repository root.

```bash
dotnet test OmniPort.sln
```

Compiled Tailwind CSS is checked in. After changing Razor utility classes, run `pnpm install --frozen-lockfile` and `pnpm build:css` from `src/Web`.

Use `/health` to check the service and **Logs** to inspect runtime diagnostics.
