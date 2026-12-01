using System;
using System.Collections.Generic;
using System.IO;

namespace WpsRemoval
{
    internal static class L
    {
        public static bool Russian { get; private set; } = true;
        public static event Action Changed;

        static readonly Dictionary<string, string> Ru = new Dictionary<string, string>
        {
            { "app.title", "Удаление WPS" },
            { "app.subtitle", "Удаление WPS Office, установленного в профиль пользователя" },
            { "identity", "Программа запущена от {0} ({1})" },
            { "role.admin", "администратор" },
            { "role.user", "обычный пользователь" },
            { "hint", "WPS удаляется у учётной записи, выбранной в списке. Если Windows попросит пароль администратора, введите его: учётная запись для удаления от этого не изменится." },

            { "sec.accounts", "Учётные записи на компьютере" },
            { "summary", "Всего: {0}   ·   WPS установлен: {1}   ·   остатки: {2}   ·   нет доступа: {3}" },
            { "col.user", "Учётная запись" },
            { "col.state", "WPS" },
            { "state.installed", "Установлен" },
            { "state.leftovers", "Остатки" },
            { "state.none", "Нет" },
            { "state.noAccess", "Нет доступа" },
            { "you", "(вы)" },
            { "btn.rescan", "Обновить список" },
            { "btn.elevate", "Проверить с правами администратора" },
            { "tip.elevate", "Windows запросит пароль администратора и откроет программу заново. Профили, которые сейчас нельзя прочитать, будут проверены." },
            { "btn.unblock", "Отменить запрет на WPS" },

            { "sec.details", "Что будет удалено" },
            { "details.empty", "Выберите учётную запись в списке слева." },
            { "lbl.account", "Учётная запись" },
            { "lbl.state", "Состояние" },
            { "lbl.profile", "Профиль" },
            { "det.willDelete", "В профиле будет удалено:" },
            { "det.folder", "  •  папка {0}" },
            { "det.registry", "  •  настройки WPS в реестре этой учётной записи и привязка файлов к WPS" },
            { "det.shortcuts", "  •  ярлыки WPS на рабочем столе и в меню «Пуск»" },
            { "det.processes", "  •  запущенные программы WPS этой учётной записи будут закрыты" },
            { "det.nothing", "В профиле этой учётной записи WPS не найден." },
            { "det.noAccess", "Профиль прочитать нельзя: у этой учётной записи нет права на чтение. Это не значит, что WPS там нет. Нажмите «Проверить с правами администратора»." },
            { "det.machineHead", "Общие компоненты WPS (если отмечено ниже):" },
            { "det.machineItems", "  •  службы и задания планировщика WPS, общие записи реестра" },
            { "det.machineNone", "  •  общих папок WPS на компьютере нет" },
            { "det.keep", "Не затрагивается: документы пользователей, Microsoft Office, другие программы." },

            { "chk.machine", "Общие компоненты: службы, Program Files, ProgramData" },
            { "chk.block", "Запретить WPS всем пользователям компьютера" },
            { "chk.backup", "Копия удалённого — рядом с программой" },
            { "tip.machine", "Службы, задания планировщика, общие записи реестра и папки WPS в Program Files и ProgramData." },
            { "tip.block", "После удаления установка и запуск WPS будут запрещены для всех пользователей этого компьютера." },
            { "tip.backup", "Перед удалением папки, ярлыки и настройки WPS копируются в папку WpsBackup рядом с программой. Если копию сделать не удастся, эти файлы не удаляются." },
            { "btn.remove", "Удалить WPS у выбранной учётной записи" },
            { "btn.removeAll", "Удалить WPS у всех учётных записей, где он найден ({0})" },

            { "sec.log", "Ход удаления" },
            { "btn.openLog", "Открыть журнал" },

            { "confirm.title", "Удаление WPS" },
            { "confirm.one", "Удалить WPS у учётной записи {0}?" },
            { "confirm.all", "Удалить WPS у этих учётных записей ({0})?\n{1}" },
            { "confirm.machineOnly", "У учётной записи {0} WPS в профиле нет. Удалить только общие компоненты WPS?" },
            { "confirm.close", "Открытые документы WPS у этих пользователей будут закрыты без сохранения. Если пользователь сейчас работает, попросите его сохранить документы." },
            { "confirm.machine", "Будут удалены и общие компоненты WPS: службы, задания, папки в Program Files." },
            { "confirm.others", "WPS останется у других учётных записей ({0}): {1}.\nПосле удаления общих компонентов он у них может перестать работать. Чтобы этого не случилось, уберите отметку «общие компоненты» или удалите WPS у всех." },
            { "confirm.block", "После удаления установка и запуск WPS будут запрещены для всех пользователей компьютера." },
            { "confirm.uac", "Windows запросит пароль администратора." },
            { "confirm.keep", "Документы пользователей не удаляются." },
            { "confirm.backup", "Копия удалённого будет сохранена в папке рядом с программой. Если копию сделать не удастся, эти файлы не удаляются." },
            { "confirm.unblock", "Отменить запрет на установку и запуск WPS на этом компьютере?" },

            { "needAdmin", "Нужны права администратора, а пароль не был введён. Ничего не изменено." },
            { "result.ok", "WPS удалён." },
            { "result.warn", "Удаление завершено, но часть элементов удалить не удалось. Подробности — в журнале внизу окна." },
            { "result.fail", "Удаление не выполнено. Подробности — в журнале внизу окна." },
            { "result.startFail", "Не удалось запустить удаление с правами администратора." },
            { "elevate.fail", "Не удалось запустить программу с правами администратора." },
            { "result.unblocked", "Запрет на WPS отменён. Чтобы он снялся полностью, перезагрузите компьютер." },

            { "log.backup", "Копия сохраняется в {0}" },
            { "log.backupFail", "Не удалось создать папку для копии. Ничего не удалено." },
            { "log.start", "Начало удаления" },
            { "log.uac", "Запрашиваю права администратора…" },
            { "log.profile", "—— Учётная запись: {0} ——" },
            { "log.noProfile", "Папка профиля не найдена" },
            { "log.processes", "Закрываю программы WPS этой учётной записи" },
            { "log.noProcesses", "Запущенных программ WPS нет" },
            { "log.hive", "Открываю реестр учётной записи" },
            { "log.assoc", "Возвращаю привязку файлов" },
            { "log.reg", "Удаляю настройки WPS из реестра" },
            { "log.files", "Удаляю папки WPS в профиле" },
            { "log.shortcuts", "Удаляю ярлыки WPS" },
            { "log.locked", "Часть файлов занята. Попросите пользователя выйти из системы и повторите удаление." },
            { "log.hiveStuck", "Реестр профиля не удалось закрыть. Перезагрузите компьютер, прежде чем этот пользователь войдёт в систему." },
            { "log.services", "Останавливаю службы WPS" },
            { "log.machine", "Удаляю общие компоненты WPS" },
            { "log.block", "Включаю запрет на WPS" },
            { "log.unblock", "Отменяю запрет на WPS" },
            { "log.done", "Готово" },
            { "log.nothing", "Удалять нечего." },
        };

        static readonly Dictionary<string, string> En = new Dictionary<string, string>
        {
            { "app.title", "WPS Removal" },
            { "app.subtitle", "Removes WPS Office installed into a user profile" },
            { "identity", "Running as {0} ({1})" },
            { "role.admin", "administrator" },
            { "role.user", "standard user" },
            { "hint", "WPS is removed from the account selected in the list. If Windows asks for an administrator password, enter it: the account being cleaned stays the same." },

            { "sec.accounts", "Accounts on this computer" },
            { "summary", "Total: {0}   ·   WPS installed: {1}   ·   leftovers: {2}   ·   no access: {3}" },
            { "col.user", "Account" },
            { "col.state", "WPS" },
            { "state.installed", "Installed" },
            { "state.leftovers", "Leftovers" },
            { "state.none", "None" },
            { "state.noAccess", "No access" },
            { "you", "(you)" },
            { "btn.rescan", "Refresh list" },
            { "btn.elevate", "Check with administrator rights" },
            { "tip.elevate", "Windows will ask for an administrator password and open the program again. Profiles that cannot be read now will be checked." },
            { "btn.unblock", "Lift the WPS block" },

            { "sec.details", "What will be removed" },
            { "details.empty", "Select an account in the list on the left." },
            { "lbl.account", "Account" },
            { "lbl.state", "Status" },
            { "lbl.profile", "Profile" },
            { "det.willDelete", "Removed from the profile:" },
            { "det.folder", "  •  folder {0}" },
            { "det.registry", "  •  WPS settings in this account's registry and file associations pointing to WPS" },
            { "det.shortcuts", "  •  WPS shortcuts on the desktop and in the Start menu" },
            { "det.processes", "  •  running WPS programs of this account will be closed" },
            { "det.nothing", "WPS was not found in this account's profile." },
            { "det.noAccess", "This profile cannot be read: the account has no permission. That does not mean WPS is absent. Click \"Check with administrator rights\"." },
            { "det.machineHead", "Shared WPS components (if selected below):" },
            { "det.machineItems", "  •  WPS services and scheduled tasks, shared registry entries" },
            { "det.machineNone", "  •  no shared WPS folders on this computer" },
            { "det.keep", "Not touched: users' documents, Microsoft Office, other programs." },

            { "chk.machine", "Shared components: services, Program Files, ProgramData" },
            { "chk.block", "Block WPS for every user of this computer" },
            { "chk.backup", "Keep a copy of removed files next to the program" },
            { "tip.machine", "Services, scheduled tasks, shared registry entries and WPS folders in Program Files and ProgramData." },
            { "tip.block", "After removal, installing and running WPS is blocked for every user of this computer." },
            { "tip.backup", "Folders, shortcuts and WPS settings are copied to a WpsBackup folder next to the program before they are removed. If the copy fails, those files are left in place." },
            { "btn.remove", "Remove WPS from the selected account" },
            { "btn.removeAll", "Remove WPS from every account that has it ({0})" },

            { "sec.log", "Progress" },
            { "btn.openLog", "Open log" },

            { "confirm.title", "Remove WPS" },
            { "confirm.one", "Remove WPS from {0}?" },
            { "confirm.all", "Remove WPS from these accounts ({0})?\n{1}" },
            { "confirm.machineOnly", "{0} has no WPS in the profile. Remove only the shared WPS components?" },
            { "confirm.close", "Open WPS documents of these users will be closed without saving. If someone is working now, ask them to save their documents." },
            { "confirm.machine", "Shared WPS components will be removed too: services, tasks, folders in Program Files." },
            { "confirm.others", "WPS stays for other accounts ({0}): {1}.\nWithout the shared components it may stop working for them. To avoid that, clear the \"shared components\" option or remove WPS from everyone." },
            { "confirm.block", "After removal, installing and running WPS will be blocked for every user of this computer." },
            { "confirm.uac", "Windows will ask for an administrator password." },
            { "confirm.keep", "Users' documents are not deleted." },
            { "confirm.backup", "A copy of the removed files will be saved in a folder next to the program. If the copy fails, those files are left in place." },
            { "confirm.unblock", "Lift the block on installing and running WPS on this computer?" },

            { "needAdmin", "Administrator rights are required and no password was entered. Nothing was changed." },
            { "result.ok", "WPS has been removed." },
            { "result.warn", "Removal finished, but some items could not be removed. See the log at the bottom of the window." },
            { "result.fail", "Removal did not complete. See the log at the bottom of the window." },
            { "result.startFail", "Could not start the removal with administrator rights." },
            { "elevate.fail", "Could not start the program with administrator rights." },
            { "result.unblocked", "The WPS block was lifted. Restart the computer to clear it completely." },

            { "log.backup", "Copy saved to {0}" },
            { "log.backupFail", "Could not create the backup folder. Nothing was removed." },
            { "log.start", "Starting removal" },
            { "log.uac", "Requesting administrator rights…" },
            { "log.profile", "—— Account: {0} ——" },
            { "log.noProfile", "Profile folder not found" },
            { "log.processes", "Closing WPS programs of this account" },
            { "log.noProcesses", "No WPS programs running" },
            { "log.hive", "Opening the account's registry" },
            { "log.assoc", "Restoring file associations" },
            { "log.reg", "Removing WPS settings from the registry" },
            { "log.files", "Deleting WPS folders in the profile" },
            { "log.shortcuts", "Deleting WPS shortcuts" },
            { "log.locked", "Some files are in use. Ask the user to sign out, then run the removal again." },
            { "log.hiveStuck", "The profile registry could not be closed. Restart the computer before this user signs in." },
            { "log.services", "Stopping WPS services" },
            { "log.machine", "Removing shared WPS components" },
            { "log.block", "Blocking WPS" },
            { "log.unblock", "Lifting the WPS block" },
            { "log.done", "Done" },
            { "log.nothing", "Nothing to remove." },
        };

        public static string T(string key)
        {
            Dictionary<string, string> map = Russian ? Ru : En;
            string value;
            return map.TryGetValue(key, out value) ? value : key;
        }

        public static void Load()
        {
            Russian = true;
            try
            {
                if (File.Exists(StorePath()) && File.ReadAllText(StorePath()).Trim().Equals("en", StringComparison.OrdinalIgnoreCase))
                    Russian = false;
            }
            catch { Russian = true; }
        }

        public static void Apply(bool russian, bool persist)
        {
            Russian = russian;
            if (persist)
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(StorePath()));
                    File.WriteAllText(StorePath(), russian ? "ru" : "en");
                }
                catch { }
            }
            Changed?.Invoke();
        }

        static string StorePath()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "WpsRemoval", "lang.txt");
        }
    }
}
