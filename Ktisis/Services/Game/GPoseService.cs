using System;

using Dalamud.Game.ClientState.Objects;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;

using Ktisis.Core.Attributes;
using Ktisis.Events;

namespace Ktisis.Services.Game;

public delegate void GPoseStateHandler(GPoseService sender, bool state);

[Singleton]
public class GPoseService : IDisposable {
	private readonly IClientState _clientState;
	private readonly IFramework _framework;
	private readonly ITargetManager _targets;
	
	private readonly Event<Action> _updateEvent;
	public event Action Update {
		add => this._updateEvent.Add(value);
		remove => this._updateEvent.Remove(value);
	}

	private readonly Event<Action<GPoseService, bool>> _gposeEvent;
	public event GPoseStateHandler StateChanged {
		add => this._gposeEvent.Add(value.Invoke);
		remove => this._gposeEvent.Remove(value.Invoke);
	}
	
	private bool _isActive;

	public bool IsGPosing => this._clientState.IsGPosing;

	public IGameObject? GPoseTarget => this._targets.GPoseTarget;
	
	public GPoseService(
		IClientState clientState,
		IFramework framework,
		ITargetManager targets,
		Event<Action> updateEvent,
		Event<Action<GPoseService, bool>> gposeEvent
	) {
		this._clientState = clientState;
		this._framework = framework;
		this._targets = targets;
		this._updateEvent = updateEvent;
		this._gposeEvent = gposeEvent;
	}

	private bool _isSubscribed;

	public void Subscribe() {
		if (this._isSubscribed) return;
		this._framework.Update += this.OnFrameworkUpdate;
		this._isSubscribed = true;
	}

	public void Reset() => this._isActive = false;

	private void OnFrameworkUpdate(IFramework sender) {
		var state = this.IsGPosing;
		if (this._isActive != state) {
			this._isActive = state;
			Ktisis.Log.Info($"GPose state changed: {state}");
			lock(this._gposeEvent)
				this._gposeEvent.Invoke(this, state);  // will this actually solve the problem or just mask it? hypothetically not all our modules that try to listen for this will be loaded, and create a race condition, this doesnt solve that but should produce the same behavior as before, just without throwing errors.
		}

		if (state) this._updateEvent.Invoke();
	}

	public void Dispose() {
		this._framework.Update -= this.OnFrameworkUpdate;
		this._isSubscribed = false;
	}
}
