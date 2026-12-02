# E-R Diagram

```mermaid
erDiagram
    USER ||--o{ BOOKING : places
    USER ||--o{ SKYMILES_TRANSACTION : earns
    USER ||--o{ NOTIFICATION : receives
    CITY ||--o{ FLIGHT : origin
    CITY ||--o{ FLIGHT : destination
    CITY ||--o{ CITY : nearest_serviced
    AIRPORT ||--o{ FLIGHT : origin_airport
    AIRPORT ||--o{ FLIGHT : destination_airport
    FLIGHT ||--o{ FLIGHT_SCHEDULE : has
    FLIGHT_SCHEDULE ||--o{ FLIGHT_FARE : priced
    SEAT_CLASS ||--o{ FLIGHT_FARE : class
    FLIGHT ||--o{ BOOKING : booked_on
    ITINERARY ||--o{ BOOKING : groups
    BOOKING ||--o{ PASSENGER : carries
    BOOKING ||--o{ PAYMENT : settled_by
    BOOKING ||--o{ NOTIFICATION : triggers
    CANCELLATION_RULE ||--o{ BOOKING : governs
```

## Notes
- `Itinerary` groups one or more `Booking` rows (round-trip / connecting) under one journey reference.
- `Flight.RowVersion` provides optimistic concurrency on seat inventory.
- `City.NearestServicedCityId` is a self-reference for unserviced-city fallback.