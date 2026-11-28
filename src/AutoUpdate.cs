using System;
using System.Threading.Tasks;

namespace PhanTrang
{
    /// <summary>What the Store said when asked for updates on its own (no dialog).</summary>
    public sealed class StoreCheck
    {
        /// <summary>How many updates of this app the Store has ready.</summary>
        public int Count;
        /// <summary>At least one is marked mandatory in Partner Center (StorePackageUpdate.Mandatory).</summary>
        public bool Mandatory;
    }

    /// <summary>The Microsoft Store as «Tự cập nhật» sees it; the real one is <see cref="StoreUpdate.RealAuto"/>, the tests use a fake.</summary>
    public interface IStoreAutoUpdater
    {
        /// <summary>True when this copy runs from the Store's MSIX package; a loose exe never asks the Store anything.</summary>
        bool HasIdentity { get; }
        /// <summary>Asks the Store, without any dialog, whether an update is ready. Throws when the Store or the network fails.</summary>
        Task<StoreCheck> CheckAsync();
        /// <summary>
        /// True when this Windows has the silent download (StoreContext.TrySilent…, Windows 10 1803 and later) and the
        /// Store allows it on this computer (automatic app updates on). Never throws.
        /// </summary>
        bool CanSilent();
        /// <summary>Downloads the update in the background, installs nothing; true when the download is complete.</summary>
        Task<bool> SilentDownloadAsync();
        /// <summary>Downloads (if needed) and installs without a dialog; Windows closes the app to install. True when done.</summary>
        Task<bool> SilentInstallAsync();
        /// <summary>The Store's own dialog to download and install (as «Cập nhật»); 'started' once the teacher said yes.</summary>
        Task<InstallResult> InstallAsync(IntPtr owner, Action started);
    }

    /// <summary>What «Tự cập nhật» shows; the app's notice card, a fake in the tests.</summary>
    public interface IAutoUpdateUi
    {
        /// <summary>True while the teacher is teaching or busy: Phấn Trắng switched on (pen, board, pointer), a menu, dialog or class card open.</summary>
        bool Busy { get; }
        /// <summary>Shows the small notice; its buttons call <see cref="AutoUpdater.Answer"/>.</summary>
        void ShowNotice(bool mandatory);
        void HideNotice();
        /// <summary>A window to own the Store's dialog (see <see cref="IUpdateUi.BeginOwner"/>).</summary>
        IntPtr BeginOwner();
        void EndOwner();
    }

    /// <summary>
    /// «Tự cập nhật» (Cài đặt › Nâng cao, on by default), for a copy installed from the Microsoft Store only:
    /// asks the Store 90 seconds after start and then every 6 hours; when there is an update, downloads it in the
    /// background where Windows allows it, and tells the teacher with a small notice once Phấn Trắng is off and
    /// nothing is open. The update is installed when the teacher quits Phấn Trắng, or at once with «Cài ngay».
    /// Phấn Trắng never closes or restarts itself on its own. The app calls <see cref="Tick"/> every 30 seconds on the UI thread.
    /// </summary>
    public sealed class AutoUpdater
    {
        public const double FirstCheck = 90, Every = 6 * 3600, RetryAfter = 3600, TickSeconds = 30;
        /// <summary>The notice waits for this many ticks in a row with nothing going on, and goes away by itself after <see cref="NoticeTicks"/>.</summary>
        public const int QuietTicks = 2, NoticeTicks = 4;

        /// <summary>Usage keys: each check of the Store, each time it had an update, each install asked for, each «Cài khi tắt app».</summary>
        public const string CountCheck = "update.auto.check", CountFound = "update.auto.found", CountInstall = "update.auto.install", CountLater = "update.auto.later";

        // what the teacher reads (the owner approves these)
        public const string Title = "Có bản Phấn Trắng mới";
        public const string Body = "Cài khi tắt app thì không gián đoạn giờ dạy. Cài ngay thì app tự đóng trong lúc cài.";
        public const string MandatoryTitle = "Cần cập nhật Phấn Trắng";
        public const string MandatoryBody = "Đây là bản bắt buộc. Thầy cô cài khi rảnh; app tự đóng trong lúc cài.";
        public const string LaterButton = "Cài khi tắt app", NowButton = "Cài ngay";

        public enum Phase
        {
            /// <summary>Waiting for the next check (or nothing to do: setting off, not a Store copy).</summary>
            Waiting,
            /// <summary>Asking the Store, or downloading in the background.</summary>
            Busy,
            /// <summary>An update is known; the notice waits for a quiet moment.</summary>
            Ready,
            /// <summary>The notice is on screen.</summary>
            Asked,
            /// <summary>The teacher chose «Cài khi tắt app».</summary>
            Later,
            /// <summary>«Cài ngay»: the Store is installing (Windows closes the app when it is done).</summary>
            Installing,
        }

        readonly IStoreAutoUpdater store;
        readonly IAutoUpdateUi ui;
        readonly Func<bool> enabled;
        readonly Action<string> count;
        double nextCheck, nextNotice;
        int quiet, shown;
        bool silent;

        public Phase State { get; private set; }
        /// <summary>The known update is mandatory.</summary>
        public bool Mandatory { get; private set; }
        /// <summary>The update was downloaded in the background (installing on quit is then quick).</summary>
        public bool Downloaded { get; private set; }

        public AutoUpdater(IStoreAutoUpdater store, IAutoUpdateUi ui, Func<bool> enabled, Action<string> count, double now)
        {
            this.store = store;
            this.ui = ui;
            this.enabled = enabled ?? (() => true);
            this.count = count ?? (k => { });
            nextCheck = now + FirstCheck;
        }

        bool Allowed
        {
            get
            {
                try { return enabled() && store.HasIdentity; }
                catch (Exception e) { Log.Write("tự cập nhật: " + e.Message); return false; }
            }
        }

        bool UiBusy
        {
            get
            {
                try { return ui.Busy; }
                catch { return true; }
            }
        }

        /// <summary>Every <see cref="TickSeconds"/>: checks when it is time, shows or hides the notice. Never throws.</summary>
        public Task Tick(double now)
        {
            try
            {
                if (!Allowed)
                {
                    if (State == Phase.Asked) { HideNotice(); State = Phase.Ready; }
                    return Done;
                }
                switch (State)
                {
                    case Phase.Waiting:
                        if (now >= nextCheck) return Check(now);
                        break;
                    case Phase.Ready:
                        if (UiBusy || now < nextNotice) { quiet = 0; break; }
                        if (++quiet < QuietTicks) break;
                        quiet = 0; shown = 0;
                        State = Phase.Asked;
                        ui.ShowNotice(Mandatory);
                        break;
                    case Phase.Asked:
                        // the teacher started teaching, or did not answer: away for now, back in a while; installing on quit still happens
                        if (UiBusy || ++shown >= NoticeTicks) { HideNotice(); State = Phase.Ready; nextNotice = now + Every; }
                        break;
                    case Phase.Later:
                        // a mandatory update is brought up again after a while (never forced)
                        if (Mandatory && now >= nextNotice) { State = Phase.Ready; quiet = 0; }
                        break;
                }
            }
            catch (Exception e) { Log.Write("tự cập nhật: " + e); }
            return Done;
        }

        static readonly Task Done = Task.FromResult(0);

        async Task Check(double now)
        {
            State = Phase.Busy;
            count(CountCheck);
            StoreCheck found;
            try { found = await store.CheckAsync(); }
            catch (Exception e)
            {
                Log.Write("tự cập nhật: kiểm tra bản mới: " + e.Message);
                State = Phase.Waiting; nextCheck = now + RetryAfter;
                return;
            }
            if (found == null || found.Count <= 0) { State = Phase.Waiting; nextCheck = now + Every; return; }
            count(CountFound);
            Mandatory = found.Mandatory;
            silent = store.CanSilent();
            if (silent)
            {
                try { Downloaded = await store.SilentDownloadAsync(); }
                catch (Exception e) { Log.Write("tự cập nhật: tải ngầm: " + e.Message); Downloaded = false; }
            }
            State = Phase.Ready; quiet = 0; nextNotice = 0;
        }

        void HideNotice()
        {
            try { ui.HideNotice(); }
            catch (Exception e) { Log.Write("tự cập nhật: " + e.Message); }
        }

        /// <summary>The notice's buttons: «Cài ngay» (true) or «Cài khi tắt app» (false). Never throws.</summary>
        public async Task Answer(bool now, double at)
        {
            if (State != Phase.Asked && State != Phase.Ready) return;
            HideNotice();
            if (!now)
            {
                count(CountLater);
                State = Phase.Later;
                nextNotice = at + Every;
                return;
            }
            count(CountInstall);
            State = Phase.Installing;
            InstallResult result = InstallResult.Failed;
            bool owned = false;
            try
            {
                IntPtr owner = ui.BeginOwner();
                owned = true;
                result = await store.InstallAsync(owner, () => { if (owned) { owned = false; ui.EndOwner(); } });
            }
            catch (Exception e) { Log.Write("tự cập nhật: cài ngay: " + e.Message); }
            finally { if (owned) { owned = false; try { ui.EndOwner(); } catch { } } }
            // Completed: Windows closes Phấn Trắng to install. Otherwise it is installed on quit as before.
            State = result == InstallResult.Completed ? Phase.Installing : Phase.Later;
            nextNotice = at + Every;
        }

        /// <summary>
        /// What quitting does with a known update while «Tự cập nhật» is on: install it without a dialog when Windows
        /// allows it; otherwise, only when the teacher chose «Cài khi tắt app», the Store's own dialog. False = nothing to do.
        /// </summary>
        public bool InstallsOnQuit
        {
            get
            {
                if (!Allowed) return false;
                if (State != Phase.Ready && State != Phase.Asked && State != Phase.Later) return false;
                return silent || State == Phase.Later;
            }
        }

        bool quitInstall, quitChose;

        /// <summary>
        /// The first step of «Thoát Phấn Trắng» (before the last usage report): decides whether <see cref="OnQuit"/>
        /// installs, counts it, and puts the notice away. True = an install follows.
        /// </summary>
        public bool PrepareQuit()
        {
            quitInstall = InstallsOnQuit;
            quitChose = State == Phase.Later;
            if (State == Phase.Asked) HideNotice();
            if (quitInstall) { count(CountInstall); State = Phase.Installing; }
            return quitInstall;
        }

        /// <summary>After <see cref="PrepareQuit"/>, once the board is put away; the app exits when the task ends (or after a time limit). Never throws.</summary>
        public async Task OnQuit()
        {
            if (!quitInstall) return;
            quitInstall = false;
            bool chose = quitChose;
            try
            {
                if (silent && await store.SilentInstallAsync()) return;
            }
            catch (Exception e) { Log.Write("tự cập nhật: cài khi tắt: " + e.Message); }
            if (!chose) return;   // never a Store dialog on quit unless the teacher asked for it
            bool owned = false;
            try
            {
                IntPtr owner = ui.BeginOwner();
                owned = true;
                await store.InstallAsync(owner, () => { if (owned) { owned = false; ui.EndOwner(); } });
            }
            catch (Exception e) { Log.Write("tự cập nhật: cài khi tắt (hộp Store): " + e.Message); }
            finally { if (owned) { try { ui.EndOwner(); } catch { } } }
        }
    }
}
