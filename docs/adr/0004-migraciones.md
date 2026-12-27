# ADR 0004 — Ejecutor explícito de migraciones PostgreSQL

Estado: aceptado para el corte de consolidación, sujeto a verificación.
Se conserva PostgreSQL/Npgsql/Dapper. Se evaluó DbUp; se elige un ejecutor Npgsql pequeño
sin dependencia adicional porque las migraciones SQL ya existen, algunas contienen sus
propios BEGIN/COMMIT y se requiere bootstrap protegido. Los scripts se incrustan en el
ensamblado de Infrastructure, se ordenan por nombre, se registran con checksum SHA-256
normalizado y se ejecutan bajo un advisory lock de sesión y transacción por migración.
No se modifica el SQL histórico. Los marcadores exteriores BEGIN/COMMIT se retiran para
que el journal comparta la transacción. Si un script registrado cambia, se detiene.
En bases históricas sin journal se reejecutan los scripts idempotentes en copia aislada;
las discrepancias se resuelven sin borrar datos ni marcar artificialmente versiones.
No ejecutar automáticamente migraciones al arrancar réplicas; operador explícito
previa copia de seguridad. La cuenta de ejecución no necesita privilegios DDL.
Rollback mediante avance correctivo o restauración probada; no ejecutar DB.SQL contra
una base existente. El bootstrap requiere una base vacía.
