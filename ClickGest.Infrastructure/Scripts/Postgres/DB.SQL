-- =============================================================================
-- CLICKGEST - SCRIPT DE BASE DE DATOS INTEGRAL (PostgreSQL)
-- Versión: 3.0 - Multi-País, Multi-Tenant & Audit-Ready
-- =============================================================================

CREATE EXTENSION IF NOT EXISTS "uuid-ossp";

-- 1. SCHEMAS DEFINITION
CREATE SCHEMA IF NOT EXISTS Management;
CREATE SCHEMA IF NOT EXISTS Security;

-- =============================================================================
-- 1.1 LIMPIEZA DE TABLAS (Orden inverso por integridad referencial)
-- =============================================================================

-- Tablas de Operaciones
DROP TABLE IF EXISTS Management."sale_items" CASCADE;
DROP TABLE IF EXISTS Management."sales" CASCADE;
DROP TABLE IF EXISTS Management."products" CASCADE;
DROP TABLE IF EXISTS Management."business_clients" CASCADE;
DROP TABLE IF EXISTS Management."suppliers" CASCADE;
DROP TABLE IF EXISTS Management."categories" CASCADE;
drop table if EXISTS Management."app_settings" cascade;
drop table if exists Management."inventory_logs" cascade;
-- Tablas de Seguridad
DROP TABLE IF EXISTS Security."onboarding_sessions" CASCADE;
DROP TABLE IF EXISTS Security."registration_requests" CASCADE;
DROP TABLE IF EXISTS Security."user_appearance" CASCADE;
DROP TABLE IF EXISTS Security."account_events" CASCADE;
DROP TABLE IF EXISTS Security."account_tokens" CASCADE;
DROP TABLE IF EXISTS Security."platform_audit" CASCADE;
DROP TABLE IF EXISTS Security."platform_admins" CASCADE;
DROP TABLE IF EXISTS Security."user_sessions" CASCADE;
DROP TABLE IF EXISTS Security."audit_logs" CASCADE;
DROP TABLE IF EXISTS Security."users" CASCADE;
DROP TABLE IF EXISTS Security."role_permissions" CASCADE;
DROP TABLE IF EXISTS Security."roles" CASCADE;
DROP TABLE IF EXISTS Security."permissions" CASCADE;
DROP TABLE IF EXISTS Security."tenant_users" cascade;
drop table if exists security."invitation_statuses" cascade;
drop table if exists Security."user_invitations" cascade;

-- Tablas Core SaaS
DROP TABLE IF EXISTS Management."customer_notifications" CASCADE;
DROP TABLE IF EXISTS Management."tenants" CASCADE;
DROP TABLE IF EXISTS Management."customers" CASCADE;

-- Tablas Maestras
DROP TABLE IF EXISTS Management."cities" CASCADE;
DROP TABLE IF EXISTS Management."states" CASCADE;
DROP TABLE IF EXISTS Management."countries" CASCADE;
DROP TABLE IF EXISTS Management."notification_channels" CASCADE;
DROP TABLE IF EXISTS Management."notification_types" CASCADE;
DROP TABLE IF EXISTS Management."subscription_statuses" CASCADE;
DROP TABLE IF EXISTS Management."subscription_plans" CASCADE;
drop table if exists Security."audit_actions" cascade;
drop table if exists Management."document_types" cascade;


-- =============================================================================
-- 2. MASTER DATA (Subscriptions, Notifications & Geography)
-- =============================================================================




CREATE TABLE Security."audit_actions" (
    "id" VARCHAR(20) PRIMARY KEY, -- 'CREATE', 'UPDATE', 'DELETE', 'LOGIN', 'EXPORT'
    "description" VARCHAR(100),
    "severity_level" INT DEFAULT 1 -- 1: Info, 2: Warning, 3: Critical
);

CREATE TABLE Management."subscription_plans" (
    "id" VARCHAR(20) PRIMARY KEY,
    "name" VARCHAR(50) NOT NULL,
    "description" TEXT,
    "max_users" INT DEFAULT 1,      -- Usuarios por Tenant
    "max_products" INT DEFAULT 50,  -- Productos por Tenant
    "max_tenants" INT DEFAULT 1,    -- Cantidad de empresas que puede crear el Customer
    "monthly_price" DECIMAL(10, 2) NOT NULL,
    "is_active" BOOLEAN DEFAULT TRUE,
    "created_at" TIMESTAMP WITH TIME ZONE DEFAULT CURRENT_TIMESTAMP
);

CREATE TABLE Management."subscription_statuses" (
    "id" VARCHAR(20) PRIMARY KEY,
    "description" VARCHAR(100) NOT NULL
);

CREATE TABLE Management."notification_types" (
    "id" VARCHAR(50) PRIMARY KEY,
    "name" VARCHAR(100) NOT NULL,
    "description" TEXT
);

CREATE TABLE Management."notification_channels" (
    "id" VARCHAR(20) PRIMARY KEY,
    "name" VARCHAR(50) NOT NULL
);

-- ESTRUCTURA GEOGRÁFICA INTERNACIONAL
CREATE TABLE Management."countries" (
    "id" VARCHAR(2) PRIMARY KEY,       -- ISO 3166-1 alpha-2 ('ES', 'MX')
    "name" VARCHAR(100) NOT NULL,
    "phone_code" VARCHAR(10),          -- '+34'
    "currency_code" VARCHAR(3) DEFAULT 'EUR'
);

CREATE TABLE Management."states" (
    "id" VARCHAR(10) PRIMARY KEY,      -- Código compuesto (ej: 'ES-28')
    "country_id" VARCHAR(2) NOT NULL REFERENCES Management."countries"("id") ON DELETE RESTRICT,
    "name" VARCHAR(100) NOT NULL,
    "code" VARCHAR(5) NOT NULL         -- '28', 'CMX'
);

CREATE TABLE Management."cities" (
    "id" VARCHAR(15) PRIMARY KEY,      -- ID único (INE o Global)
    "state_id" VARCHAR(10) NOT NULL REFERENCES Management."states"("id") ON DELETE RESTRICT,
    "name" VARCHAR(100) NOT NULL
);

CREATE TABLE Security."invitation_statuses" (
    "id" VARCHAR(20) PRIMARY KEY, -- 'PENDING', 'ACCEPTED', 'EXPIRED', 'CANCELED'
    "description" VARCHAR(100),
    "is_active" BOOLEAN DEFAULT TRUE
);

CREATE TABLE Management."document_types" (
    "id" VARCHAR(10) PRIMARY KEY, -- 'DNI', 'CIF', 'NIE', 'RUT', 'PASSPORT'
    "country_id" VARCHAR(2) REFERENCES Management."countries"("id"),
    "description" VARCHAR(100) NOT NULL
);



-- =============================================================================
-- 3. SEED DATA (Initial Load)
-- =============================================================================

INSERT INTO Management."subscription_plans" 
("id", "name", "monthly_price", "max_users", "max_products", "max_tenants") VALUES
('trial',   'Prueba Gratuita',      0.00,  1,  20, 1),
('basic',   'Emprendedor', 19.90, 2, 500, 1),
('premium', 'Corporativo', 49.90, 10, 0,  5) -- 0 = Ilimitado en productos
ON CONFLICT (id) DO NOTHING;

INSERT INTO Management."subscription_statuses" ("id", "description") VALUES
('trialing', 'Periodo de prueba activo'),
('active', 'Suscripción pagada y al día'),
('past_due', 'Pago fallido (Periodo de gracia)'),
('unpaid', 'Pago fallido (Acceso restringido)'),
('canceled', 'Suscripción cancelada') ON CONFLICT DO NOTHING;

INSERT INTO Management."notification_types" (id, name, description) VALUES
('TRIAL_EXPIRING_7D', 'Aviso Trial (7 días)', 'Aviso preventivo'),
('TRIAL_EXPIRING_1D', 'Aviso Trial (1 día)', 'Aviso crítico'),
('SUB_EXPIRED', 'Suscripción Expirada', 'Bloqueo de acceso'),
('PAYMENT_SUCCESS', 'Pago Confirmado', 'Confirmación de pago') ON CONFLICT DO NOTHING;

INSERT INTO Management."notification_channels" (id, name) VALUES
('EMAIL', 'Email'), ('SMS', 'SMS'), ('IN_APP', 'Campanita') ON CONFLICT DO NOTHING;

INSERT INTO Management."countries" ("id", "name", "phone_code", "currency_code") 
VALUES ('ES', 'España', '+34', 'EUR') ON CONFLICT DO NOTHING;

-- Insertamos los valores iniciales (Seed)
INSERT INTO Security."invitation_statuses" ("id", "description") VALUES
('PENDING', 'Invitación enviada, esperando respuesta'),
('ACCEPTED', 'El usuario aceptó la invitación'),
('EXPIRED', 'El token ha caducado'),
('CANCELED', 'La invitación fue anulada por el administrador')
ON CONFLICT (id) DO NOTHING;

INSERT INTO Security."audit_actions" ("id", "description", "severity_level") VALUES
('CREATE', 'Creación de un nuevo registro', 1),
('UPDATE', 'Modificación de un registro existente', 1),
('DELETE', 'Eliminación (Física o Soft Delete)', 2),
('PURGE',  'Eliminación permanente de datos', 3),
('LOGIN',  'Acceso al sistema', 1),
('LOGOUT', 'Cierre de sesión', 1),
('EXPORT', 'Exportación de datos sensibles', 2),
('FAILED_LOGIN', 'Intento de acceso fallido', 2)
ON CONFLICT (id) DO NOTHING;


INSERT INTO Management."document_types" ("id", "country_id", "description") VALUES
('NIF', 'ES', 'NIF (Persona física - DNI/NIE)'),
('CIF', 'ES', 'NIF (Persona jurídica - empresas)'),
('NIE', 'ES', 'NIE (Extranjeros residentes)'),
('OTR', 'ES', 'Otro documento probatorio')
ON CONFLICT (id) DO NOTHING;


-- =============================================================================
-- 4. CORE ENTITIES (Customers & Tenants)
-- =============================================================================

CREATE TABLE Management."customers" (
    "id" UUID PRIMARY KEY DEFAULT uuid_generate_v4(),
    "full_name" VARCHAR(150) NOT NULL, 
    "tax_id" VARCHAR(20) UNIQUE NOT NULL,
    "contact_email" VARCHAR(150) UNIQUE NOT NULL,
    "stripe_customer_id" VARCHAR(100),
    "plan_id" VARCHAR(20) DEFAULT 'trial' REFERENCES Management."subscription_plans"("id"),
    "status_id" VARCHAR(20) DEFAULT 'trialing' REFERENCES Management."subscription_statuses"("id"),
    "subscription_end_date" TIMESTAMP WITH TIME ZONE,
    "trial_end_date" TIMESTAMP WITH TIME ZONE,
    "is_active" BOOLEAN DEFAULT TRUE,
    "created_at" TIMESTAMP WITH TIME ZONE DEFAULT CURRENT_TIMESTAMP,
    "updated_at" TIMESTAMP WITH TIME ZONE DEFAULT CURRENT_TIMESTAMP
);

CREATE TABLE Management."tenants" (
    "id" UUID PRIMARY KEY DEFAULT uuid_generate_v4(),
    "customer_id" UUID NOT NULL REFERENCES Management."customers"("id") ON DELETE CASCADE,
    "commercial_name" VARCHAR(150) NOT NULL, 
    "legal_name" VARCHAR(150), 
    "tax_id" VARCHAR(20), 
    "address" VARCHAR(255),
    "postal_code" VARCHAR(10),
    
    -- Localización Internacional Corregida
    "country_id" VARCHAR(2) DEFAULT 'ES' REFERENCES Management."countries"("id"),
    "state_id" VARCHAR(10) REFERENCES Management."states"("id"),
    "city_id" VARCHAR(15) REFERENCES Management."cities"("id"),
    
    "is_subscription_active" BOOLEAN DEFAULT FALSE,
    "created_at" TIMESTAMP WITH TIME ZONE DEFAULT CURRENT_TIMESTAMP,
    "updated_at" TIMESTAMP WITH TIME ZONE DEFAULT CURRENT_TIMESTAMP
);

-- =============================================================================
-- 5. SECURITY (RBAC)
-- =============================================================================

CREATE TABLE Security."permissions" (
    "id" UUID PRIMARY KEY DEFAULT uuid_generate_v4(),
    "code" VARCHAR(100) UNIQUE NOT NULL, 
    "description" VARCHAR(255),
    "is_active" BOOLEAN DEFAULT TRUE
);

CREATE TABLE Security."roles" (
    "id" UUID PRIMARY KEY DEFAULT uuid_generate_v4(),
    "tenant_id" UUID NOT NULL REFERENCES Management."tenants"("id") ON DELETE CASCADE,
    "name" VARCHAR(50) NOT NULL, 
    "description" VARCHAR(255),
    "is_active" BOOLEAN DEFAULT TRUE,
    "created_at" TIMESTAMP WITH TIME ZONE DEFAULT CURRENT_TIMESTAMP,
    CONSTRAINT "uq_roles_tenant_name" UNIQUE ("tenant_id", "name")
);

CREATE TABLE Security."role_permissions" (
    "role_id" UUID NOT NULL REFERENCES Security."roles"("id") ON DELETE CASCADE,
    "permission_id" UUID NOT NULL REFERENCES Security."permissions"("id") ON DELETE CASCADE,
    PRIMARY KEY ("role_id", "permission_id")
);

CREATE TABLE Security."users" (
    "id" UUID PRIMARY KEY DEFAULT uuid_generate_v4(),
    "email" VARCHAR(150) UNIQUE NOT NULL, -- El email es único en TODO el sistema
    "password_hash" TEXT NOT NULL,
    "full_name" VARCHAR(100) NOT NULL,
    "is_active" BOOLEAN DEFAULT TRUE,
    "created_at" TIMESTAMP WITH TIME ZONE DEFAULT CURRENT_TIMESTAMP
);

-- 4. TABLA INTERMEDIA: MEMBRESÍA (Tenant + User + Role)
-- Esta es la que permite que un User esté en muchos Tenants
CREATE TABLE Security."tenant_users" (
    "tenant_id" UUID NOT NULL REFERENCES Management."tenants"("id") ON DELETE CASCADE,
    "user_id" UUID NOT NULL REFERENCES Security."users"("id") ON DELETE CASCADE,
    "role_id" UUID REFERENCES Security."roles"("id") ON DELETE SET NULL,
    "joined_at" TIMESTAMP WITH TIME ZONE DEFAULT CURRENT_TIMESTAMP,
    PRIMARY KEY ("tenant_id", "user_id")
);

-- =============================================================================
-- 6. BUSINESS OPERATIONS & SALES
-- =============================================================================

CREATE TABLE Management."categories" (
    "id" UUID PRIMARY KEY DEFAULT uuid_generate_v4(),
    "tenant_id" UUID NOT NULL REFERENCES Management."tenants"("id") ON DELETE CASCADE,
    "name" VARCHAR(100) NOT NULL,
    "is_active" BOOLEAN DEFAULT TRUE
);

CREATE TABLE Management."suppliers" (
    "id" UUID PRIMARY KEY DEFAULT uuid_generate_v4(),
    "tenant_id" UUID NOT NULL REFERENCES Management."tenants"("id") ON DELETE CASCADE,
    "company_name" VARCHAR(150) NOT NULL,
    "tax_id" VARCHAR(20),
    "is_active" BOOLEAN DEFAULT TRUE
);

CREATE TABLE Management."business_clients" (
    "id" UUID PRIMARY KEY DEFAULT uuid_generate_v4(),
    "tenant_id" UUID NOT NULL REFERENCES Management."tenants"("id") ON DELETE CASCADE,
    "full_name" VARCHAR(150) NOT NULL,
    "tax_id" VARCHAR(20),
    "is_active" BOOLEAN DEFAULT TRUE
);

CREATE TABLE Management."products" (
    "id" UUID PRIMARY KEY DEFAULT uuid_generate_v4(),
    "tenant_id" UUID NOT NULL REFERENCES Management."tenants"("id") ON DELETE CASCADE,
    "category_id" UUID REFERENCES Management."categories"("id") ON DELETE SET NULL,
    "supplier_id" UUID REFERENCES Management."suppliers"("id") ON DELETE SET NULL,
    "name" VARCHAR(200) NOT NULL,
    "sku" VARCHAR(50), 
    "base_price" DECIMAL(18, 2) NOT NULL DEFAULT 0.00,
    "tax_percentage" INT DEFAULT 21,
    "current_stock" INT DEFAULT 0,
    "is_active" BOOLEAN DEFAULT TRUE,
    "created_at" TIMESTAMP WITH TIME ZONE DEFAULT CURRENT_TIMESTAMP
);

CREATE TABLE Management."sales" (
    "id" UUID PRIMARY KEY DEFAULT uuid_generate_v4(),
    "tenant_id" UUID NOT NULL REFERENCES Management."tenants"("id") ON DELETE CASCADE,
    "user_id" UUID NOT NULL REFERENCES Security."users"("id"),
    "business_client_id" UUID REFERENCES Management."business_clients"("id"),
    "invoice_number" VARCHAR(50) NOT NULL, 
    "issue_date" TIMESTAMP WITH TIME ZONE DEFAULT CURRENT_TIMESTAMP,
    "net_amount" DECIMAL(18, 2) NOT NULL DEFAULT 0.00, -- Base imponible
    "tax_amount" DECIMAL(18, 2) NOT NULL DEFAULT 0.00, -- Cuota IVA
    "total_amount" DECIMAL(18, 2) NOT NULL,            -- Total factura
    "previous_record_hash" TEXT, -- Veri*factu
    "signature_hash" TEXT,       -- Veri*factu
    "is_annulled" BOOLEAN DEFAULT FALSE,
    "created_at" TIMESTAMP WITH TIME ZONE DEFAULT CURRENT_TIMESTAMP
);

CREATE TABLE Management."sale_items" (
    "id" UUID PRIMARY KEY DEFAULT uuid_generate_v4(),
    "sale_id" UUID NOT NULL REFERENCES Management."sales"("id") ON DELETE CASCADE,
    "product_id" UUID NOT NULL REFERENCES Management."products"("id"),
    "quantity" INT NOT NULL,
    "unit_price" DECIMAL(18, 2) NOT NULL,
    "total_line" DECIMAL(18, 2) NOT NULL
);

-- =============================================================================
-- 7. AUDIT & NOTIFICATIONS
-- =============================================================================

CREATE TABLE Security."audit_logs" (
    "id" UUID PRIMARY KEY DEFAULT uuid_generate_v4(),
    "tenant_id" UUID NOT NULL REFERENCES Management."tenants"("id") ON DELETE CASCADE,
    "user_id" UUID REFERENCES Security."users"("id") ON DELETE SET NULL,
    "action_id" VARCHAR(20) NOT NULL REFERENCES Security."audit_actions"("id"),
    "entity_name" VARCHAR(50) NOT NULL,
    "entity_id" UUID,
    "old_values" JSONB,
    "new_values" JSONB,
    "created_at" TIMESTAMP WITH TIME ZONE DEFAULT CURRENT_TIMESTAMP
);

CREATE TABLE Management."customer_notifications" (
    "id" UUID PRIMARY KEY DEFAULT uuid_generate_v4(),
    "customer_id" UUID NOT NULL REFERENCES Management."customers"("id") ON DELETE CASCADE,
    "type_id" VARCHAR(50) NOT NULL REFERENCES Management."notification_types"("id"),
    "channel_id" VARCHAR(20) NOT NULL REFERENCES Management."notification_channels"("id"),
    "title" VARCHAR(200), 
    "message" TEXT,       
    "sent_at" TIMESTAMP WITH TIME ZONE DEFAULT CURRENT_TIMESTAMP,
    "read_at" TIMESTAMP WITH TIME ZONE
);


-- =============================================================================
-- TABLAS ADICIONALES PARA ESCALABILIDAD SaaS
-- =============================================================================

-- 1. LOG DE INVENTARIOS (Trazabilidad total del stock)
CREATE TABLE Management."inventory_logs" (
    "id" UUID PRIMARY KEY DEFAULT uuid_generate_v4(),
    "tenant_id" UUID NOT NULL REFERENCES Management."tenants"("id") ON DELETE CASCADE,
    "product_id" UUID NOT NULL REFERENCES Management."products"("id") ON DELETE CASCADE,
    "user_id" UUID REFERENCES Security."users"("id") ON DELETE SET NULL,
    "movement_type" VARCHAR(20) NOT NULL, -- 'SALE', 'MANUAL_ADJUST', 'RESTOCK', 'DAMAGE', 'RETURN'
    "quantity" INT NOT NULL,              -- Positivo para entradas, negativo para salidas
    "previous_stock" INT NOT NULL,        -- Stock antes del movimiento
    "new_stock" INT NOT NULL,             -- Stock después del movimiento
    "reason" TEXT,                        -- Nota explicativa (ej: "Rotura en almacén")
    "reference_id" UUID,                  -- ID de la venta o documento relacionado
    "created_at" TIMESTAMP WITH TIME ZONE DEFAULT CURRENT_TIMESTAMP
);

-- 2. APP SETTINGS (Personalización por Empresa/Tenant)
CREATE TABLE Management."app_settings" (
    "tenant_id" UUID PRIMARY KEY REFERENCES Management."tenants"("id") ON DELETE CASCADE,
    "logo_url" TEXT,
    "primary_color" VARCHAR(7) DEFAULT '#3B82F6', -- Hexadecimal
    "secondary_color" VARCHAR(7) DEFAULT '#1E293B',
    "invoice_footer" TEXT,
    "invoice_prefix" VARCHAR(10) DEFAULT 'INV-',
    "timezone" VARCHAR(50) DEFAULT 'UTC',
    "currency_symbol" VARCHAR(5) DEFAULT '€',
    "updated_at" TIMESTAMP WITH TIME ZONE DEFAULT CURRENT_TIMESTAMP
);



-- 3. USER INVITATIONS (Gestión de onboarding)
CREATE TABLE Security."user_invitations" (
    "id" UUID PRIMARY KEY DEFAULT uuid_generate_v4(),
    "tenant_id" UUID NOT NULL REFERENCES Management."tenants"("id") ON DELETE CASCADE,
    "role_id" UUID REFERENCES Security."roles"("id") ON DELETE SET NULL,
    "email" VARCHAR(150) NOT NULL,
    "token" TEXT UNIQUE NOT NULL,
    "invited_by" UUID REFERENCES Security."users"("id"),
    
    -- Status Normalizado
    "status_id" VARCHAR(20) DEFAULT 'PENDING' REFERENCES Security."invitation_statuses"("id"), 
    
    "expires_at" TIMESTAMP WITH TIME ZONE NOT NULL,
    "accepted_at" TIMESTAMP WITH TIME ZONE,
    "created_at" TIMESTAMP WITH TIME ZONE DEFAULT CURRENT_TIMESTAMP
);

-- =============================================================================
-- 8. INDEXES
-- =============================================================================
CREATE INDEX idx_tenant_users_user ON Security."tenant_users"("user_id");
CREATE INDEX idx_tenants_customer_id ON Management."tenants"("customer_id");
CREATE INDEX idx_tenants_geo_location ON Management."tenants"("country_id", "state_id", "city_id");
CREATE INDEX idx_products_tenant_id ON Management."products"("tenant_id");
CREATE UNIQUE INDEX idx_unique_invoice_per_tenant ON Management."sales" ("tenant_id", "invoice_number");

CREATE INDEX idx_audit_logs_action ON Security."audit_logs"("action_id");

CREATE INDEX idx_invitations_status ON Security."user_invitations"("status_id");


CREATE INDEX idx_notif_customer_unread ON Management."customer_notifications"("customer_id") 
WHERE "read_at" IS NULL AND "channel_id" = 'IN_APP';


ALTER TABLE Management."customers" 
ADD COLUMN "document_type_id" VARCHAR(10) REFERENCES Management."document_types"("id");

ALTER TABLE Management."tenants" 
ADD COLUMN "document_type_id" VARCHAR(10) REFERENCES Management."document_types"("id");
