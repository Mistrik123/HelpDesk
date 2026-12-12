-- Выполнить один раз после schema.sql. Время отсчитывается от начала транзакции.
BEGIN;

INSERT INTO employees (id, full_name, position, department) VALUES
    (1, 'Орлова Анна Игоревна', 'Бухгалтер', 'Бухгалтерия'),
    (2, 'Петров Иван Олегович', 'Инженер', 'ИТ'),
    (3, 'Котов Максим Андреевич', 'Техник', 'ИТ');

INSERT INTO equipment (id, inventory_number, name, department) VALUES
    (1, 'INV-001', 'Принтер HP', 'Бухгалтерия'),
    (2, 'INV-002', 'Компьютер Lenovo', 'Бухгалтерия');

INSERT INTO tickets (id, author_id, equipment_id, assignee_id, title, description, priority, status, created_at) VALUES
    (41, 1, 1, NULL, 'Застревает бумага', '', 'Low', 'New', now() - interval '1 hour'),
    (42, 1, 2, 2, 'Компьютер не включается', 'Нет реакции на кнопку питания.', 'Critical', 'InProgress', now() - interval '5 hours'),
    (43, 1, 1, 2, 'Полосы при печати', 'Проверить картридж.', 'High', 'Resolved', now() - interval '6 hours'),
    (44, 1, 2, 2, 'Не работает мышь', 'Заменить мышь.', 'Normal', 'Closed', now() - interval '48 hours'),
    (45, 1, 1, NULL, 'Повторная заявка на принтер', 'Дубликат заявки 41.', 'Low', 'Cancelled', now() - interval '30 minutes');

INSERT INTO ticket_status_history (ticket_id, from_status, to_status, changed_at, changed_by) VALUES
    (42, 'New', 'InProgress', now() - interval '4 hours', 2),
    (43, 'New', 'InProgress', now() - interval '5 hours', 2),
    (43, 'InProgress', 'Resolved', now() - interval '2 hours', 2),
    (44, 'New', 'InProgress', now() - interval '47 hours', 2),
    (44, 'InProgress', 'Resolved', now() - interval '45 hours', 2),
    (44, 'Resolved', 'Closed', now() - interval '44 hours', 1),
    (45, 'New', 'Cancelled', now() - interval '25 minutes', 1);

INSERT INTO comments (ticket_id, author_id, content) VALUES
    (42, 2, 'Начал диагностику блока питания.');

ALTER TABLE employees ALTER COLUMN id RESTART WITH 4;
ALTER TABLE equipment ALTER COLUMN id RESTART WITH 3;
ALTER TABLE tickets ALTER COLUMN id RESTART WITH 46;
COMMIT;

SELECT id, title, priority, status, created_at AT TIME ZONE 'UTC' AS created_utc
FROM tickets ORDER BY id;
