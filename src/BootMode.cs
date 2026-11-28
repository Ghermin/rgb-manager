using System.Security.AccessControl;
using System.Security.Principal;

namespace RgbManager;

/// <summary>
/// Instance lancée au démarrage de Windows (--boot, tâche planifiée « RgbManager-Boot », compte SYSTEM) :
/// elle applique la couleur choisie avant l'écran de connexion, au lieu de laisser l'effet arc-en-ciel du matériel
/// jusqu'à l'ouverture de session. Pas d'icône ni de menu. Elle s'arrête dès que l'instance de la session prend le relais.
/// Objets « Global\ » : visibles entre la session 0 (SYSTEM) et celle de l'utilisateur, réservés à SYSTEM et aux admins.
/// </summary>
static class BootMode
{
    const string StopName = @"Global\RgbManager.BootStop";   // l'instance de la session demande l'arrêt
    const string BootName = @"Global\RgbManager.Boot";       // tenu par l'instance de démarrage tant qu'elle tourne
    const string TrayName = @"Global\RgbManager.Tray";       // tenu par l'instance de la session

    public static int Run(bool admin)
    {
        // Déclencheur rejoué alors qu'une session tourne déjà (sortie d'hibernation…) : rien à faire.
        if (Exists(TrayName))
        {
            Log.W("Démarrage de Windows : l'appli tourne déjà dans une session, rien à faire");
            return 0;
        }

        using var running = new Mutex(true, BootName, out bool created, MutexAccess());
        if (!created) return 0;
        using var stop = new EventWaitHandle(false, EventResetMode.AutoReset, StopName, out _, EventAccess());

        var engine = new Engine(Settings.Load(), admin);
        engine.Start();
        Log.W("Démarrage de Windows : couleurs appliquées en attendant l'ouverture de session");
        stop.WaitOne();
        Log.W("Démarrage de Windows : la session prend le relais");
        engine.Stop();
        running.ReleaseMutex();
        return 0;
    }

    /// <summary>
    /// Appelé par l'instance de la session au lancement : arrête l'instance de démarrage et attend qu'elle ait rendu
    /// le matériel (pas deux programmes sur les mêmes appareils). Sans effet si elle ne tourne pas.
    /// </summary>
    public static void TakeOver()
    {
        try
        {
            using var stop = EventWaitHandle.OpenExisting(StopName, EventWaitHandleRights.Modify | EventWaitHandleRights.Synchronize);
            stop.Set();
        }
        catch
        {
            return; // pas d'instance de démarrage (ou appli lancée sans droits admin)
        }
        try
        {
            using var boot = Mutex.OpenExisting(BootName, MutexRights.Synchronize | MutexRights.Modify);
            bool owned;
            try { owned = boot.WaitOne(10_000); }
            catch (AbandonedMutexException) { owned = true; }
            if (owned) boot.ReleaseMutex();
            else Log.W("Démarrage de Windows : l'instance de démarrage ne s'arrête pas");
        }
        catch
        {
            // déjà fermée
        }
    }

    /// <summary>Marque « une session tourne » pour l'instance de démarrage. À garder pendant toute la vie de l'appli.</summary>
    public static Mutex HoldTray()
    {
        try { return new Mutex(true, TrayName, out _, MutexAccess()); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or WaitHandleCannotBeOpenedException)
        {
            return null; // lancée sans droits admin : l'instance de démarrage ne la verra pas
        }
    }

    static bool Exists(string name)
    {
        try
        {
            using var m = Mutex.OpenExisting(name, MutexRights.Synchronize);
            return true;
        }
        catch (WaitHandleCannotBeOpenedException) { return false; }
        catch (UnauthorizedAccessException) { return true; }
    }

    static SecurityIdentifier System => new(WellKnownSidType.LocalSystemSid, null);
    static SecurityIdentifier Admins => new(WellKnownSidType.BuiltinAdministratorsSid, null);

    static MutexSecurity MutexAccess()
    {
        var s = new MutexSecurity();
        s.AddAccessRule(new MutexAccessRule(System, MutexRights.FullControl, AccessControlType.Allow));
        s.AddAccessRule(new MutexAccessRule(Admins, MutexRights.FullControl, AccessControlType.Allow));
        return s;
    }

    static EventWaitHandleSecurity EventAccess()
    {
        var s = new EventWaitHandleSecurity();
        s.AddAccessRule(new EventWaitHandleAccessRule(System, EventWaitHandleRights.FullControl, AccessControlType.Allow));
        s.AddAccessRule(new EventWaitHandleAccessRule(Admins, EventWaitHandleRights.FullControl, AccessControlType.Allow));
        return s;
    }
}
