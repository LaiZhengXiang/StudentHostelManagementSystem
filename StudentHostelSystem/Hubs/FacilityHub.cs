using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace StudentHostelSystem.Hubs;

// Real-time slot & booking updates (PIC: Desmond Ong Li Heng)
[Authorize]
public class FacilityHub : Hub
{
}
