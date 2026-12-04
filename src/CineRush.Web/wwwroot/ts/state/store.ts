export type StoreListener<T> = (state: T) => void;

export class Store<T extends object> {
  private state: T;
  private readonly listeners = new Set<StoreListener<T>>();

  constructor(initialState: T) {
    this.state = initialState;
  }

  public getState(): T {
    return this.state;
  }

  public setState(updater: Partial<T> | ((prev: T) => T)): void {
    this.state =
      typeof updater === "function" ? updater(this.state) : { ...this.state, ...updater };

    for (const listener of this.listeners) {
      listener(this.state);
    }
  }

  public subscribe(listener: StoreListener<T>): () => void {
    this.listeners.add(listener);
    return () => {
      this.listeners.delete(listener);
    };
  }
}
