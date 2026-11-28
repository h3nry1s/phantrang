using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Windows.Foundation;
using ApiInformation = Windows.Foundation.Metadata.ApiInformation;
using Windows.Services.Store;

namespace PhanTrang
{
    /// <summary>How a request to download and install the Store's update ended.</summary>
    public enum InstallResult { Completed, Canceled, Failed }

    /// <summary>What the teacher is told when «Cập nhật» is done.</summary>
    public enum UpdateOutcome
    {
        /// <summary>The Store has nothing newer for this copy.</summary>
        Latest,
        /// <summary>The teacher said no (in Phấn Trắng's question or in the Store's own dialog).</summary>
        Declined,
        /// <summary>The Store downloaded and installed the update; Windows usually closes the app for it.</summary>
        Installed,
        /// <summary>No checking from inside the app (not installed from the Store, or the Store said no): its page was opened instead.</summary>
        OpenedStore,
        /// <summary>Neither the Store app nor its web page could be opened.</summary>
        NoStore,
    }

    /// <summary>The Microsoft Store as «Cập nhật» sees it; the real one is <see cref="StoreUpdate.Real"/>, the tests use a fake.</summary>
    public interface IStoreUpdater
    {
        /// <summary>True when this copy runs from the Store's MSIX package (only then can it ask the Store about itself).</summary>
        bool HasIdentity { get; }
        /// <summary>How many updates of this app the Store has ready.</summary>
        Task<int> CountUpdatesAsync();
        /// <summary>
        /// Asks the Store to download and install them; its dialogs are owned by the window 'owner'. 'started' is called
        /// once the Store has begun downloading (the teacher has answered its dialog), long before the task ends.
        /// </summary>
        Task<InstallResult> InstallAsync(IntPtr owner, Action started);
    }

    /// <summary>What «Cập nhật» shows the teacher along the way; the app's own windows, a fake in the tests.</summary>
    public interface IUpdateUi
    {
        /// <summary>A short note that does not stop the lesson (above the toolbar).</summary>
        void Status(string text);
        /// <summary>The question before installing; true = go ahead.</summary>
        bool Confirm(string text);
        /// <summary>A window to own the Store's dialogs, shown above the board while they are open.</summary>
        IntPtr BeginOwner();
        /// <summary>Gives the board back; called once the Store's dialog is answered, and again (harmlessly) at the end.</summary>
        void EndOwner();
        /// <summary>Opens an address with Windows (the Store app or the browser); false when it could not.</summary>
        bool Open(string address);
    }

    /// <summary>
    /// «Cập nhật»: a copy installed from the Microsoft Store checks for, downloads and installs its update itself
    /// (Windows.Services.Store.StoreContext). Any other copy, or when the Store's API fails, opens Phấn Trắng's page
    /// in the Store instead. Runs with await on the UI thread, so drawing never waits for the Store.
    /// </summary>
    public sealed class StoreUpdate
    {
        /// <summary>Phấn Trắng in the Microsoft Store (Partner Center); the only place this id is written.</summary>
        public const string ProductId = "9N4CWVRK45FF";
        public const string StoreAddress = "ms-windows-store://pdp/?ProductId=" + ProductId;
        public const string WebAddress = "https://apps.microsoft.com/detail/" + ProductId;

        /// <summary>Where «Cập nhật» falls back to, in order: the Store app, then its page in the browser.</summary>
        public static readonly string[] Pages = { StoreAddress, WebAddress };

        /// <summary>Usage keys: every press, each install asked of the Store, each time the Store's page was opened instead.</summary>
        public const string CountCheck = "update.check", CountInstall = "update.install", CountStore = "update.store";

        public const string Checking = "Đang kiểm tra bản mới trên Microsoft Store…";
        public const string Downloading = "Microsoft Store đang tải bản mới. Khi cài xong, Phấn Trắng sẽ tự đóng; thầy cô mở lại là dùng được bản mới.";
        public const string Question = "Đã có bản mới của Phấn Trắng trên Microsoft Store.\n\nTải và cài ngay? Thầy cô vẫn dạy tiếp được trong lúc tải. Khi cài xong, Phấn Trắng sẽ tự đóng; thầy cô mở lại là dùng được bản mới.";

        /// <summary>Ask the Store from inside the app only when it has a package identity; otherwise go straight to the Store's page.</summary>
        public static bool AskStore(bool hasIdentity) { return hasIdentity; }

        /// <summary>The message after «Cập nhật», or null when there is nothing to add (the Store's page is already open).</summary>
        public static string Message(UpdateOutcome outcome, string version)
        {
            switch (outcome)
            {
                case UpdateOutcome.Latest: return "Phấn Trắng đang là bản mới nhất trên Microsoft Store (phiên bản " + version + ").";
                case UpdateOutcome.Installed: return "Đã cài xong bản mới. Thầy cô tắt Phấn Trắng rồi mở lại để dùng bản mới.";
                case UpdateOutcome.NoStore: return "Không mở được Microsoft Store. Thầy cô thử mở Store rồi vào Thư viện › Nhận bản cập nhật.";
                default: return null;
            }
        }

        readonly IStoreUpdater store;
        readonly IUpdateUi ui;
        readonly Action<string> count;

        public StoreUpdate(IStoreUpdater store, IUpdateUi ui, Action<string> count)
        {
            this.store = store;
            this.ui = ui;
            this.count = count ?? (k => { });
        }

        /// <summary>The whole «Cập nhật»: never throws; whatever goes wrong ends on the Store's page.</summary>
        public async Task<UpdateOutcome> RunAsync()
        {
            count(CountCheck);
            bool ask;
            try { ask = AskStore(store.HasIdentity); }
            catch (Exception e) { Log.Write("cập nhật: không biết có gói Store không: " + e.Message); ask = false; }
            if (!ask) return OpenStore();

            int updates;
            try
            {
                ui.Status(Checking);
                updates = await store.CountUpdatesAsync();
            }
            catch (Exception e) { Log.Write("cập nhật: kiểm tra bản mới: " + e); return OpenStore(); }
            if (updates <= 0) return UpdateOutcome.Latest;
            if (!ui.Confirm(Question)) return UpdateOutcome.Declined;

            count(CountInstall);
            InstallResult result;
            bool finished = false;
            try
            {
                IntPtr owner = ui.BeginOwner();
                try
                {
                    // the board is the teacher's again as soon as the download starts; it may take minutes
                    result = await store.InstallAsync(owner, () => { if (finished) return; ui.EndOwner(); ui.Status(Downloading); });
                }
                finally { finished = true; ui.EndOwner(); }
            }
            catch (Exception e) { Log.Write("cập nhật: tải và cài: " + e); return OpenStore(); }
            switch (result)
            {
                case InstallResult.Completed: return UpdateOutcome.Installed;
                case InstallResult.Canceled: return UpdateOutcome.Declined;
                default: Log.Write("cập nhật: Microsoft Store báo không cài được"); return OpenStore();
            }
        }

        UpdateOutcome OpenStore()
        {
            count(CountStore);
            foreach (var page in Pages)
            {
                try { if (ui.Open(page)) return UpdateOutcome.OpenedStore; }
                catch (Exception e) { Log.Write("cập nhật: mở " + page + ": " + e.Message); }
            }
            return UpdateOutcome.NoStore;
        }

        /// <summary>The Microsoft Store itself (Windows.Services.Store). Only touched when the app has a package identity.</summary>
        public static IStoreUpdater Real() { return new StoreApi(); }

        /// <summary>The same, for «Tự cập nhật» (checks without a dialog, silent download where Windows has it).</summary>
        public static IStoreAutoUpdater RealAuto() { return new StoreApi(); }

        sealed class StoreApi : IStoreUpdater, IStoreAutoUpdater
        {
            // object, not StoreContext: the WinRT types are loaded only when the Store is really asked
            object context, updates;

            public bool HasIdentity { get { return Settings.Packaged; } }

            public Task<int> CountUpdatesAsync() { return Count(); }

            public Task<InstallResult> InstallAsync(IntPtr owner, Action started) { return Install(owner, started); }

            public Task<StoreCheck> CheckAsync() { return Check(); }

            public Task<bool> SilentDownloadAsync() { return Silent(false); }

            public Task<bool> SilentInstallAsync() { return Silent(true); }

            public bool CanSilent()
            {
                try { return SilentAllowed(); }
                catch (Exception e) { Log.Write("tự cập nhật: không hỏi được tải ngầm: " + e.Message); return false; }
            }

            [MethodImpl(MethodImplOptions.NoInlining)]
            async Task<StoreCheck> Check()
            {
                var ctx = StoreContext.GetDefault();
                context = ctx;
                IReadOnlyList<StorePackageUpdate> list = await Done(ctx.GetAppAndOptionalStorePackageUpdatesAsync());
                updates = list;
                bool mandatory = false;
                foreach (var u in list) if (u.Mandatory) mandatory = true;
                return new StoreCheck { Count = list.Count, Mandatory = mandatory };
            }

            // TrySilent… and CanSilentlyDownloadStorePackageUpdates came with Windows 10 1803 (build 17134); asked by name
            // so an older Windows simply says no instead of failing to load the method
            [MethodImpl(MethodImplOptions.NoInlining)]
            bool SilentAllowed()
            {
                const string type = "Windows.Services.Store.StoreContext";
                if (!ApiInformation.IsMethodPresent(type, "TrySilentDownloadStorePackageUpdatesAsync")
                    || !ApiInformation.IsMethodPresent(type, "TrySilentDownloadAndInstallStorePackageUpdatesAsync")
                    || !ApiInformation.IsPropertyPresent(type, "CanSilentlyDownloadStorePackageUpdates")) return false;
                var ctx = (StoreContext)(context ?? (context = StoreContext.GetDefault()));
                return ctx.CanSilentlyDownloadStorePackageUpdates;
            }

            [MethodImpl(MethodImplOptions.NoInlining)]
            async Task<bool> Silent(bool install)
            {
                var ctx = (StoreContext)context;
                var list = (IReadOnlyList<StorePackageUpdate>)updates;
                if (ctx == null || list == null || list.Count == 0) return false;
                var result = await Done(install ? ctx.TrySilentDownloadAndInstallStorePackageUpdatesAsync(list) : ctx.TrySilentDownloadStorePackageUpdatesAsync(list));
                if (result.OverallState != StorePackageUpdateState.Completed) Log.Write("tự cập nhật: " + (install ? "cài" : "tải") + " ngầm: " + result.OverallState);
                return result.OverallState == StorePackageUpdateState.Completed;
            }

            [MethodImpl(MethodImplOptions.NoInlining)]
            async Task<int> Count()
            {
                var ctx = StoreContext.GetDefault();
                context = ctx;
                IReadOnlyList<StorePackageUpdate> list = await Done(ctx.GetAppAndOptionalStorePackageUpdatesAsync());
                updates = list;
                return list.Count;
            }

            [MethodImpl(MethodImplOptions.NoInlining)]
            async Task<InstallResult> Install(IntPtr owner, Action started)
            {
                var ctx = (StoreContext)context;
                var list = (IReadOnlyList<StorePackageUpdate>)updates;
                // a desktop app must say which window owns the Store's dialogs before it shows them
                if (owner != IntPtr.Zero) ((IInitializeWithWindow)(object)ctx).Initialize(owner);
                var op = ctx.RequestDownloadAndInstallStorePackageUpdatesAsync(list);
                var ui = SynchronizationContext.Current;   // the Store reports on its own thread; 'started' belongs to the UI thread
                int told = 0;
                op.Progress = (o, st) =>
                {
                    // past Pending: the teacher has said yes in the Store's dialog and the download is under way
                    if (st.PackageUpdateState == StorePackageUpdateState.Pending || started == null || Interlocked.Exchange(ref told, 1) == 1) return;
                    if (ui != null) ui.Post(_ => started(), null); else started();
                };
                var result = await Done(op);
                switch (result.OverallState)
                {
                    case StorePackageUpdateState.Completed: return InstallResult.Completed;
                    case StorePackageUpdateState.Canceled: return InstallResult.Canceled;
                    default: Log.Write("cập nhật: trạng thái " + result.OverallState); return InstallResult.Failed;
                }
            }

            // Awaiting WinRT operations by hand: the .NET helpers for it (AsTask, GetAwaiter) are bound to the single
            // Windows.winmd of the Windows SDK, which a plain Windows has not; only the per-namespace WinMetadata files.
            static Task<R> Done<R>(IAsyncOperation<R> op)
            {
                var tcs = new TaskCompletionSource<R>();
                op.Completed = (o, status) => Finish(tcs, status, o.ErrorCode, () => o.GetResults());
                return tcs.Task;
            }

            static Task<R> Done<R, P>(IAsyncOperationWithProgress<R, P> op)
            {
                var tcs = new TaskCompletionSource<R>();
                op.Completed = (o, status) => Finish(tcs, status, o.ErrorCode, () => o.GetResults());
                return tcs.Task;
            }

            static void Finish<R>(TaskCompletionSource<R> tcs, AsyncStatus status, Exception error, Func<R> results)
            {
                try
                {
                    if (status == AsyncStatus.Completed) tcs.TrySetResult(results());
                    else if (status == AsyncStatus.Canceled) tcs.TrySetCanceled();
                    else tcs.TrySetException(error ?? new InvalidOperationException("Microsoft Store: " + status));
                }
                catch (Exception e) { tcs.TrySetException(e); }
            }
        }

        [ComImport, Guid("3E68D4BD-7135-4D10-8018-9FB6D9F33FA1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IInitializeWithWindow
        {
            void Initialize(IntPtr hwnd);
        }
    }
}
