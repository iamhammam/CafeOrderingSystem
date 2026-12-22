# Café Ordering System — Production Handover & Operations Guide

## 1. System Overview
The **Café Ordering System** is a real-time, high-performance digital ordering and table management platform built for modern cafés and restaurants. 

### Core Architecture
- **Backend**: ASP.NET Core 8 Minimal API, EF Core 8 (SQLite / PostgreSQL), SignalR for instant real-time updates across client and staff interfaces.
- **Frontend**: React 18, Vite, TypeScript, Tailwind CSS / custom CSS variables, Code-split lazy modules.
- **Security & Session Management**: Static Table QR codes map to dynamic live sessions. When a table session is completed and reset by staff (`CompleteAndReset`), the old session token is permanently invalidated (returning HTTP 410 Gone), ensuring previous guests cannot re-access or order on settled tables.

---

## 2. Staff Management & Account Creation
To manage staff accounts, roles, and permissions (Manager, Waiter/Staff, Kitchen):

1. **Access the Admin Dashboard**:
   - Log in with an administrator/manager account and navigate to the **Users** management section (`/admin/users` or via the manager dashboard).
2. **Add a New User**:
   - Click **Add User** / **Create Staff Account**.
   - Enter the staff member's **Username**, **Full Name**, and secure **Password**.
   - Select the appropriate **Role**:
     - `Manager`: Full administrative access (menu management, analytics, tables, staff accounts, audit logs).
     - `Staff` / `Waiter`: Floor management, order serving, table assistance, payment confirmation (Cash/CliQ), and table reset.
     - `Kitchen`: Dedicated kitchen display system (KDS) interface to view pending/preparing orders and mark them ready.
   - Click **Save**.

---

## 3. Adding New Tables, Locations & QR Code Generation
To add physical tables, set zones/locations, and generate or print table QR codes without redeploying:

1. **Navigate to Table Administration**:
   - Log in as a Manager and navigate to **Tables** (`/admin/tables`).
2. **Add a New Table**:
   - Fill out the **New Table** form:
     - **Zone / Location**: Enter the seating location/zone (e.g., `Indoor`, `Terrace`, `VIP`, `Bar`).
     - **Table Number**: Enter the unique integer table number (e.g., `10`, `15`).
   - Click **Add**. The table is instantly persisted in the PostgreSQL database with location metadata and appears immediately in the FloorPage filters and real-time map.
3. **Generate & Print QR Codes**:
   - Click the **QR Codes** link (`/manager/qr`) from the tables management page.
   - The system automatically generates permanent static QR codes (`/t/{tableCode}`) for each table.
   - Click **Print** or download individual PNG QR codes for tabletop printing. When table sessions are reset, session tokens rotate securely while the physical QR code remains valid.

---

## 4. Menu & Category Management
To configure menu items, categories, and item imagery:

1. **Navigate to Menu Management**:
   - Open the Manager Dashboard and select **Menu** (`/admin/menu`).
2. **Manage Categories**:
   - Add new categories (e.g., Hot Drinks, Desserts, Pastries) or reorder existing ones.
3. **Add / Edit Menu Items**:
   - Click **Add Item** or edit an existing dish/drink.
   - Provide the **Name**, **Description**, **Price**, and assign it to a category.
   - **Image Optimization**: Upload high-quality WebP or JPEG images. For optimal mobile performance, images are compressed and served efficiently.
   - Set availability toggles (e.g., in stock / out of stock) for instant real-time reflection on the guest menu.

---

## 5. Production Database Cleanup & Reset
Before launching live in a real café, clear out any test or demonstration data:

1. **Database Connection**:
   - Configure your production connection string in `appsettings.Production.json` or via environment variables (`ConnectionStrings__DefaultConnection`).
2. **Resetting Test Data**:
   - You can execute a fresh database migration and seed script, or use the database management tool to clear test orders, invoices, and transient sessions while retaining baseline configuration (menu templates and admin accounts).
   - Ensure SQLite / PostgreSQL permissions are properly secured on your production server.

---

## 6. Required Environment Variables & Production Startup

### Environment Variables
- `ASPNETCORE_ENVIRONMENT`: Set to `Production`
- `ConnectionStrings__DefaultConnection`: Database connection string (PostgreSQL or SQLite path)
- `JwtSettings__Secret`: Secure secret key for authentication tokens

### Build & Startup Commands
1. **Build Frontend**:
   ```bash
   cd src/ClientApp
   npm install
   npm run build
   ```
2. **Build & Run Backend**:
   ```bash
   cd ../Api
   dotnet publish -c Release -o ./publish
   dotnet ./publish/CafeOrdering.Api.dll --urls "http://0.0.0.0:5080"
   ```
