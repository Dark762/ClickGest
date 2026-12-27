# Registro progresivo de ClickGest

## Contrato de experiencia

1. Crear cuenta: correo electrónico y contraseña. El servidor responde 202 de forma uniforme para solicitudes válidas, incluidos correos existentes. El envío es por SMTP: nueva cuenta recibe código de un solo uso, cuenta existente recibe notificación de inicio/recuperación. Nunca se muestra si está registrada.
2. Verificar: presentar correo, código y la misma contraseña; se crea la cuenta verificada, todavía sin empresa. Código y contraseña deben coincidir para evitar que un tercero registre un correo ajeno con una contraseña elegida por él y consiga que el propietario lo active. Caduca en 30 minutos. No se almacenan contraseñas en claro.
3. Login: exclusivamente correo y contraseña. Si el usuario verificado no tiene membresía y no es operador SaaS provisionado, recibe una sesión opaca de incorporación de 30 minutos, **sin JWT, refresh token, rol ni permiso comercial**. Puede reanudar iniciando sesión. El frontend la conserva solo en memoria; no se guarda en cookies, IndexedDB ni archivos. Los endpoints de negocio existentes requieren JWT y contexto tenant, por lo que la sesión limitada no los autoriza.
4. Perfil: nombre y apellidos; se conserva en PostgreSQL. El usuario elige configurar su negocio (empresa o autónomo), aceptar invitación o dejar para más adelante. Los datos personales/fiscales no se exigen al registrar la cuenta.
5. Alta de negocio: nombre, país del catálogo, tipo y número de documento del titular; razón social solo si distinta. Se reutiliza el correo verificado, no se pide dos veces el documento. Se admiten DNI, NIF, CIF, NIE, TIE, pasaporte y otros tipos configurados. España es el país inicial actualmente sembrado; el catálogo es extensible y los documentos genéricos no se limitan a un país. No se afirma que un documento de identidad sustituya obligaciones fiscales: completar datos fiscales propios al utilizar módulos que los necesiten. Cliente, tenant, Owner y membresía se crean en una transacción con auditoría y se revoca la sesión limitada. Se requiere nuevo login para recibir JWT comercial. No vincular automáticamente un negocio existente por número fiscal.
6. Si ya hay empresa, usar invitación o acceso existente. La incorporación no evita control de suscripción, membresías ni permisos; el endpoint legado POST /api/Customers devuelve 410 para impedir bypass.

## Desarrollo y operación

- Migración incremental 0009 antes de iniciar API. No usar bootstrap destructivo.
- SMTP debe configurarse con Mail__Host, Mail__From, Mail__Port, Mail__Username, Mail__Password (solo secretos locales). Sin SMTP no se crea una cuenta nueva ni se devuelve código de desarrollo. Comprobar envío real y expiración.
- Rate-limit por IP existente, límite por email de tres solicitudes en 15 minutos. La contraseña y los códigos solo se envían al servidor por conexión segura; no se encolan offline. Ante desconexión se muestra error, se reintenta explícitamente; ninguna operación se simula confirmada.
- La cuenta existente y el perfil no requieren nuevos datos personales para hacer login. El flujo de invitación preexistente conserva sus reglas; al usarlo desde una cuenta verificada se cancela la sesión de incorporación.
- Pruebas HTTP con SMTP simulado: no se puede iniciar sesión antes de verificar; código incorrecto/reutilizado, cuenta existente, sesión limitada sin tenant, perfil, alta y revocación, TIE, carrera de alta y auditoría. Verificar además entrega SMTP y experiencia real en web y MAUI, desconexión/reconexión. Aún no se ha ejecutado la migración en el entorno del propietario.

## Cuenta y empresas después del onboarding
En el menú Mi cuenta se puede actualizar el nombre y gestionar sesiones. Mis empresas permite a titulares autorizados crear otra empresa dentro de los límites del plan y acceder mediante reautenticación. Las invitaciones solo se aceptan desde el enlace del correo, no se pide código de invitación en onboarding.
