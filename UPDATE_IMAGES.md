# 🎨 AirlineReservation - Pexels Images Integration Guide

Since Direct HTML file modifications aren't working due to encoding issues, please **manually update** these views with Pexels images using Your IDE's Find & Replace:

---

##  **1️⃣ HOME PAGE** (`Views/Home/Index.cshtml`)

### Hero Image
**Find:**
```
style="--hero-img:url('https://images.unsplash.com/photo-1436491865332-7a61a109cc05?auto=format&fit=crop&w=2400&q=70')"
```
**Replace with:**
```
style="--hero-img:url('https://images.pexels.com/photos/3721461/pexels-photo-3721461.jpeg?auto=compress&cs=tinysrgb&w=2400&h=900&fit=crop')"
```

### New York Card
**Find:**
```
style="background-image:url('https://images.unsplash.com/photo-1496442226666-8d4d0e62e6e9?auto=format&fit=crop&w=800&q=70')"
```
**Replace with:**
```
style="background-image:url('https://images.pexels.com/photos/3721464/pexels-photo-3721464.jpeg?auto=compress&cs=tinysrgb&w=800&h=400&fit=crop')"
```

### Los Angeles Card
**Find:**
```
style="background-image:url('https://images.unsplash.com/photo-1534190760961-74e8c1b5c3da?auto=format&fit=crop&w=800&q=70')"
```
**Replace with:**
```
style="background-image:url('https://images.pexels.com/photos/2398220/pexels-photo-2398220.jpeg?auto=compress&cs=tinysrgb&w=800&h=400&fit=crop')"
```

---

## **2️⃣ FLIGHT RESULTS** (`Views/Flight/Results.cshtml`)

Add airplane/runway images for flight listings where needed.

---

## **3️⃣ ABOUT PAGE** (`Views/Home/About.cshtml`)

Add professional airline/team imagery:
- Company values section
- Team photos
- Office/facility images

---

## **4️⃣ CONTACT PAGE** (`Views/Home/Contact.cshtml`)

Add customer service/support imagery

---

## **Integration Steps:**

1. Open each `.cshtml` file in Visual Studio
2. Use **Ctrl+H** (Find & Replace)
3. Copy the "Find" text
4. Paste the "Replace with" text
5. Click "Replace All"
6. Save the file

---

## **Free Pexels Image URLs** (High Quality Travel/Airline Theme)

### Airplanes & Airports
- https://images.pexels.com/photos/3721461/pexels-photo-3721461.jpeg (Inside cabin)
- https://images.pexels.com/photos/3721464/pexels-photo-3721464.jpeg (Runway)
- https://images.pexels.com/photos/3769968/pexels-photo-3769968.jpeg (Airplane in sky)

### Destinations
- https://images.pexels.com/photos/2398220/pexels-photo-2398220.jpeg (LA coast)
- https://images.pexels.com/photos/1619317/pexels-photo-1619317.jpeg (NYC lights)
- https://images.pexels.com/photos/699122/pexels-photo-699122.jpeg (City skyline)
- https://images.pexels.com/photos/1174360/pexels-photo-1174360.jpeg (Beach)
- https://images.pexels.com/photos/604298/pexels-photo-604298.jpeg (Mountain landscape)

### Travel & Tourism
- https://images.pexels.com/photos/3807517/pexels-photo-3807517.jpeg (Travel gear)
- https://images.pexels.com/photos/1418632/pexels-photo-1418632.jpeg (Suitcase)
- https://images.pexels.com/photos/950541/pexels-photo-950541.jpeg (Globe)

---

## **Tips:**
✅ All Pexels images are **free to use** commercially  
✅ **No attribution required** (but appreciated!)  
✅ Images auto-compress via CDN = **fast loading**  
✅ `auto=compress&cs=tinysrgb` = automatically optimized quality  

---

**After updating all images, test in browser and take screenshots!** 📸
